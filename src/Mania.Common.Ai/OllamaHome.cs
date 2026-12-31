namespace Mania.Common.Ai;

/// <summary>Finds the one Ollama the Mania programs share, and brings in the copy Retro Mania used to keep to itself.</summary>
public static class OllamaHome
{
    /// <summary>
    /// The folder Ollama is in, or is to be installed in. A copy in the program's own folder is moved to the shared
    /// folder when both are on one drive, which takes a moment whatever its size. On another drive it stays where it
    /// is and is recorded, so that many GB are never copied and never land on a drive the user didn't choose.
    /// </summary>
    /// <param name="own">Where the program kept its own copy, or would have.</param>
    /// <param name="shared">The suite's usual folder for it.</param>
    public static string Settle(AiSettings settings, string own, string shared)
    {
        // A copy in the program's own folder comes before a recorded one elsewhere: the folder was moved, and the old
        // one is about to be deleted.
        if (settings.OllamaFolder is { } recorded && IsThere(recorded)
            && (string.Equals(recorded, shared, StringComparison.OrdinalIgnoreCase) || !IsThere(own)))
            return recorded;
        if (IsThere(shared))
        {
            settings.SetOllamaFolder(shared);
            return shared;
        }
        var oneDrive = string.Equals(Path.GetPathRoot(Path.GetFullPath(own)), Path.GetPathRoot(Path.GetFullPath(shared)), StringComparison.OrdinalIgnoreCase);
        if (!IsThere(own))
            return oneDrive ? shared : own;
        var place = oneDrive && Move(own, shared) ? shared : own;
        settings.SetOllamaFolder(place);
        return place;
    }

    public static bool IsThere(string folder) => File.Exists(Path.Combine(folder, "ollama.exe"));

    private static bool Move(string from, string to)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            // Renamed, never copied. Refused while it is running, or when the target is there: then it stays where it is.
            Directory.Move(from, to);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
