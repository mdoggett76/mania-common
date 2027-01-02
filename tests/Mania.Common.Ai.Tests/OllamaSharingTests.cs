using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;

namespace Mania.Common.Ai.Tests;

/// <summary>
/// The shared Ollama outlives the program that started it. A small web server compiled as "ollama.exe" stands in for it, on a
/// port of its own.
/// </summary>
public sealed class OllamaSharingTests : IDisposable
{
    private readonly TempShared _shared = new();
    private readonly HttpClient _http = new();
    private readonly int _port = FreePort();

    private string Folder => _shared.Folder.OllamaFolder;

    private string Address => $"http://localhost:{_port}";

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public void Dispose()
    {
        _http.Dispose();
        _shared.Dispose();
    }

    private OllamaLocal Program() => new(_http, Folder, "", Address);

    private async Task<bool> Answers(OllamaLocal ollama, bool wanted)
    {
        for (var i = 0; i < 100; i++)
        {
            if (await ollama.IsRunningAsync(default) == wanted)
                return wanted;
            await Task.Delay(100);
        }
        return !wanted;
    }

    /// <summary>Compiles the stand-in with the C# compiler every Windows has.</summary>
    private void Install()
    {
        Directory.CreateDirectory(Folder);
        var source = Path.Combine(Folder, "stand-in.cs");
        File.WriteAllText(source, """
            using System; using System.Net; using System.Net.Sockets; using System.Text;
            static class P { static int Main() {
                var l = new TcpListener(IPAddress.Loopback, PORT);
                l.ExclusiveAddressUse = true;
                try { l.Start(); } catch (SocketException) { return 1; }
                while (true) using (var c = l.AcceptTcpClient()) try {
                    var s = c.GetStream(); s.Read(new byte[4096], 0, 4096);
                    var b = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"); s.Write(b, 0, b.Length);
                } catch (System.IO.IOException) { }
            } }
            """.Replace("PORT", _port.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var compiler = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var build = Process.Start(new ProcessStartInfo(compiler, ["/nologo", "/out:" + Path.Combine(Folder, "ollama.exe"), source]) { UseShellExecute = false })!;
        build.WaitForExit();
        Assert.Equal(0, build.ExitCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_runs_until_the_last_program_closes_in_either_order(bool starterClosesFirst)
    {
        if (!OperatingSystem.IsWindows())
            return; // jobs are Windows' own
        Install();
        using var first = Program();
        using var second = Program();
        using var onlooker = Program();
        Assert.True(await first.EnsureRunningAsync(default));
        Assert.True(await second.EnsureRunningAsync(default));
        var (leaves, stays) = starterClosesFirst ? (first, second) : (second, first);
        leaves.Dispose();
        await Task.Delay(1000);
        Assert.True(await onlooker.IsRunningAsync(default));
        stays.Dispose();
        Assert.False(await Answers(onlooker, wanted: false));
    }

    [Fact]
    public async Task Two_programs_opening_together_share_one()
    {
        if (!OperatingSystem.IsWindows())
            return;
        Install();
        using var first = Program();
        using var second = Program();
        var came = await Task.WhenAll(first.EnsureRunningAsync(default), second.EnsureRunningAsync(default));
        Assert.True(came[0] && came[1]);
        first.Dispose();
        await Task.Delay(1000);
        // Whichever of the two won, it is still there for the other.
        Assert.True(await second.IsRunningAsync(default));
        second.Dispose();
        using var onlooker = Program();
        Assert.False(await Answers(onlooker, wanted: false));
    }

    [Fact]
    public async Task It_is_started_again_when_something_else_stops_it()
    {
        if (!OperatingSystem.IsWindows())
            return;
        Install();
        using var program = Program();
        using var keeper = new OllamaKeeper(() => program, TimeSpan.FromMilliseconds(200));
        Assert.True(await Answers(program, wanted: true));
        // As a version of a Mania program from before this rule does when it closes.
        var exe = Path.Combine(Folder, "ollama.exe");
        foreach (var process in Process.GetProcessesByName("ollama").Where(p => string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)))
        {
            process.Kill();
            process.WaitForExit();
        }
        Assert.True(await Answers(program, wanted: true));
        keeper.Dispose();
        program.Dispose();
        using var onlooker = Program();
        Assert.False(await Answers(onlooker, wanted: false));
    }

    [Fact]
    public async Task A_closed_program_starts_nothing()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "ollama.exe"), "never run");
        var program = Program();
        program.Dispose();
        Assert.False(await program.EnsureRunningAsync(default));
    }

    [Fact]
    public async Task Nothing_is_looked_for_while_it_isnt_needed_and_trouble_doesnt_end_the_looking()
    {
        var asked = 0;
        using var keeper = new OllamaKeeper(() => ++asked == 1 ? throw new IOException("busy") : null, TimeSpan.FromMilliseconds(10));
        for (var i = 0; i < 100 && asked < 3; i++)
            await Task.Delay(50);
        Assert.True(asked >= 3);
    }

    [Fact]
    public void Every_program_makes_the_same_name_for_a_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Ollama");
        Assert.Equal(OllamaHold.NameFor(folder), OllamaHold.NameFor(folder.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(OllamaHold.NameFor(folder), OllamaHold.NameFor(folder + "2"));
        Assert.Matches(@"^Local\\Mania\.Ollama\.[0-9A-F]{16}$", OllamaHold.NameFor(folder));
    }

    [Fact]
    public void Unpacking_keeps_the_models_and_refuses_a_file_outside_the_folder()
    {
        var zip = Path.Combine(_shared.Folder.Path, "o.zip");
        _shared.Write(Path.Combine(_shared.Folder.Path, "x"), "");
        void Zip(params string[] names)
        {
            File.Delete(zip);
            using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
            foreach (var name in names)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(name);
            }
        }
        Directory.CreateDirectory(Path.Combine(Folder, "models"));
        File.WriteAllText(Path.Combine(Folder, "models", "m"), "a model");
        File.WriteAllText(Path.Combine(Folder, "ollama.exe"), "old");
        Zip("ollama.exe", "lib/ollama/gpu.dll");
        OllamaLocal.Unpack(zip, Folder);
        Assert.Equal("ollama.exe", File.ReadAllText(Path.Combine(Folder, "ollama.exe")));
        Assert.True(File.Exists(Path.Combine(Folder, "lib", "ollama", "gpu.dll")));
        Assert.Equal("a model", File.ReadAllText(Path.Combine(Folder, "models", "m")));
        Zip("../outside", "ollama.exe");
        Assert.Throws<InvalidDataException>(() => OllamaLocal.Unpack(zip, Folder));
        Assert.False(File.Exists(Path.Combine(_shared.Folder.Path, "outside")));
    }
}
