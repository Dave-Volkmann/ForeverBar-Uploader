using System.Diagnostics;
using Microsoft.Win32;

namespace ForeverBar.Uploader;

internal static class WindowsInstallationHints
{
    // Conservative global process guard: do not clean any account while a
    // supported game client might be running. Do not query privileged modules
    // or assume that a missing window means the process has exited.
    public static bool WowStopped()
    {
        try
        {
            var processes = Process.GetProcesses();
            try
            {
                foreach (var process in processes)
                {
                    string name;
                    try { name = process.ProcessName; }
                    catch (InvalidOperationException) { continue; } // Process already exited.
                    if (name.StartsWith("Wow", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("World of Warcraft", StringComparison.OrdinalIgnoreCase)) return false;
                }
                return true;
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or UnauthorizedAccessException or
            InvalidOperationException or NotSupportedException)
        { return false; }
    }

    public static IReadOnlyList<string> LocalRoots()
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if ((drive.DriveType is DriveType.Fixed or DriveType.Removable) && drive.IsReady)
                    roots.Add(drive.RootDirectory.FullName);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return roots;
    }

    public static IReadOnlyList<string> Get()
    {
        var hints = new List<string>();
        void Add(string? path) { if (!string.IsNullOrWhiteSpace(path)) hints.Add(path); }

        foreach (var name in new[] { "Wow", "WowClassic", "WowForever", "Wow-64" })
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    try { Add(Path.GetDirectoryName(process.MainModule?.FileName)); }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
                }
            }

        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                foreach (var name in new[] { "World of Warcraft", "World of Warcraft Forever" })
                {
                    using var key = root.OpenSubKey(@"SOFTWARE\Blizzard Entertainment\" + name);
                    Add(key?.GetValue("InstallPath") as string);
                    Add(key?.GetValue("InstallLocation") as string);
                }
                using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var sub in uninstall.GetSubKeyNames())
                {
                    using var key = uninstall.OpenSubKey(sub);
                    var name = key?.GetValue("DisplayName") as string;
                    if (name is null ||
                        !(name.StartsWith("World of Warcraft", StringComparison.OrdinalIgnoreCase) ||
                          name.Equals("WoW Forever", StringComparison.OrdinalIgnoreCase))) continue;
                    Add(key?.GetValue("InstallLocation") as string);
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or IOException or UnauthorizedAccessException or ArgumentException) { }
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var parent in new[] { Path.Combine(profile, "Games"), Path.Combine(profile, "Blizzard"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            if (string.IsNullOrWhiteSpace(parent)) continue;
            foreach (var name in new[] { "World of Warcraft", "WoW Forever", "WoWForever", "World of Warcraft Forever" })
                Add(Path.Combine(parent, name));
        }
        return hints.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
