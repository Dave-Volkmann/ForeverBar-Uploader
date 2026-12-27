namespace ForeverBar.Uploader.Core;

/// <summary>Build a per-user Windows startup command without bypassing ClickOnce activation.</summary>
public static class StartupCommand
{
    // Keep these identical to the ClickOnce publish profile.
    public const string Publisher = "Azeroth Forever";
    public const string Product = "ForeverBar Uploader";

    public static bool IsClickOnce(string? value) => bool.TryParse(value, out var deployed) && deployed;

    public static string? Create(bool clickOnce, string executable, string programs, string windows,
        Func<string, bool> exists)
    {
        if (!clickOnce) return $"\"{executable}\" --tray";
        if (string.IsNullOrWhiteSpace(programs) || string.IsNullOrWhiteSpace(windows)) return null;
        var shortcut = Path.Combine(programs, Publisher, Product + ".appref-ms");
        var explorer = Path.Combine(windows, "explorer.exe");
        // Never start the version-specific ClickOnce cache executable.
        return exists(shortcut) && exists(explorer) ? $"\"{explorer}\" \"{shortcut}\"" : null;
    }
}
