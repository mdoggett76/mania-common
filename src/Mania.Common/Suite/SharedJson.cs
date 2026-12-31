using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mania.Common.Suite;

/// <summary>
/// A JSON file several programs change. A change is made while holding a lock file beside it, starting from what
/// the file holds at that moment, and is swapped in whole. Values this version doesn't know are kept.
/// </summary>
internal static class SharedJson
{
    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true };

    /// <summary>A lock older than this was left by a program that stopped half-way.</summary>
    private static readonly TimeSpan Abandoned = TimeSpan.FromSeconds(30);

    /// <summary>The object in the file; null when there is no file or it can't be understood.</summary>
    public static JsonObject? Read(string file)
    {
        try
        {
            return Patiently(() =>
            {
                // Shared in full, so that reading never stops another program swapping in a new file.
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return JsonNode.Parse(reader.ReadToEnd()) as JsonObject;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Tries again a few times when Windows refuses because another program has the file at that moment.</summary>
    private static T Patiently<T>(Func<T> work)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                return work();
            }
            catch (Exception e) when (i < 5 && (e is IOException or UnauthorizedAccessException)
                && e is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(20);
            }
        }
    }

    /// <summary>
    /// Changes the file. False when it couldn't be: another program held it too long, it can't be written, or it is
    /// there but can't be read, in which case it is left for the user rather than replaced.
    /// </summary>
    public static bool Change(string file, Action<JsonObject> change, TimeSpan? wait = null)
    {
        var held = file + ".lock";
        var until = DateTime.UtcNow + (wait ?? TimeSpan.FromSeconds(5));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var refused = 0;
            while (!Take(held, ref refused))
            {
                if (DateTime.UtcNow >= until)
                    return false;
                Thread.Sleep(50);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        try
        {
            var root = File.Exists(file) ? Read(file) : [];
            if (root is null)
                return false;
            change(root);
            File.WriteAllText(file + ".new", root.ToJsonString(Written));
            return Patiently(() =>
            {
                File.Move(file + ".new", file, overwrite: true);
                return true;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try
            {
                File.Delete(held);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>How many times in a row making the lock may fail with no lock to be seen, before it counts as impossible.</summary>
    private const int MostRefusals = 10;

    private static bool Take(string held, ref int refused)
    {
        try
        {
            using var _ = new FileStream(held, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var made = File.GetLastWriteTimeUtc(held);
            // No file (which reads as the year 1601): the other program let go just after this one looked, or
            // Windows is still deleting it. Only when that keeps happening is it a folder that can't be written.
            if (made.Year <= 1601)
            {
                if (++refused >= MostRefusals)
                    throw;
                return false;
            }
            refused = 0;
            if (DateTime.UtcNow - made > Abandoned)
                File.Delete(held);
            return false;
        }
    }

    /// <summary>A text value of an object; null when it is missing or something else.</summary>
    public static string? Text(JsonNode? node, string name) =>
        node is JsonObject o && o[name] is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;

    /// <summary>The format number of a file; 1 when it gives none.</summary>
    public static int Format(JsonObject root) => root["format"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 1;
}
