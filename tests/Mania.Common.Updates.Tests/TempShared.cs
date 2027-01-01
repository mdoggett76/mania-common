using Mania.Common.Suite;

namespace Mania.Common.Updates.Tests;

/// <summary>A shared folder of the test's own, removed afterwards.</summary>
public sealed class TempShared : IDisposable
{
    public SharedFolder Folder { get; } = new(Path.Combine(Path.GetTempPath(), "mania-" + Guid.NewGuid().ToString("N")));

    public void Write(string file, string text)
    {
        Directory.CreateDirectory(Folder.Path);
        File.WriteAllText(file, text);
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder.Path))
            Directory.Delete(Folder.Path, recursive: true);
    }
}
