namespace ForeverBar.Uploader.Core;

/// <summary>Finds local WoW installations without reading character data or executing files.</summary>
public static class InstallationDiscovery
{
    private static readonly string[] GameExecutables = ["Wow.exe", "WowClassic.exe", "WowForever.exe", "Wow-64.exe"];
    private static readonly string[] CommonNames = ["World of Warcraft", "World of Warcraft Forever", "WoW Forever", "WoWForever", "WoW"];
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "WindowsApps", "ProgramData", "Users", "$Recycle.Bin", "System Volume Information",
        "AppData", "Data", "WTF", "Interface", "Cache", "Logs", "Screenshots", "node_modules", ".git",
        "bin", "obj", "vendor", "WinSxS"
    };
    public static bool IsValidSelection(string path)
    {
        var normalized = Normalize(path, allowRemote: true);
        if (normalized is null || !Directory.Exists(normalized)) return false;
        return Classify(normalized) > 0 || Children(normalized).Any(p => Classify(p) > 0);
    }

    /// <summary>Returns all equally suitable folders; the caller must ask when there are several.</summary>
    public static IReadOnlyList<string> Find(IEnumerable<string> hints, IEnumerable<string> localRoots,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var roots = localRoots.Select(p => Normalize(p)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var candidates = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Inspect(string path, bool inspectChildren)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var normalized = Normalize(path);
            if (normalized is null || !Directory.Exists(normalized)) return;
            void InspectOne(string p)
            {
                if (!checkedPaths.Add(p)) return;
                var score = Classify(p);
                if (score > 0) candidates[p] = score;
            }
            InspectOne(normalized);
            if (inspectChildren)
                foreach (var child in Children(normalized)) { cancellationToken.ThrowIfCancellationRequested(); InspectOne(child); }
        }

        // Fast paths: already running game, registry entries, and conventional folders on local drives.
        foreach (var hint in hints) Inspect(hint, true);
        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Inspect(root, false);
            foreach (var parent in new[] { root, Path.Combine(root, "Blizzard"), Path.Combine(root, "Games"),
                Path.Combine(root, "Gaming"), Path.Combine(root, "Battle.net"), Path.Combine(root, "Program Files"),
                Path.Combine(root, "Program Files (x86)"), Path.Combine(root, "Games", "Blizzard") })
                foreach (var name in CommonNames) Inspect(Path.Combine(parent, name), true);
        }

        // Prefer a real ForeverBar installation over bare WoW. If no such fast-path hit exists,
        // search a bounded number of directories on local drives; never follow junctions.
        if (!candidates.Values.Contains(2))
        {
            var queue = new Queue<(string Path, int Depth)>(roots.Select(p => (p, 0)));
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const int maxDirectories = 8000, maxDepth = 5;
            while (queue.Count > 0 && visited.Count < maxDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (path, depth) = queue.Dequeue();
                if (!visited.Add(path)) continue;
                Inspect(path, false);
                if (depth >= maxDepth || (candidates.TryGetValue(path, out var score) && score == 2)) continue;
                foreach (var child in Children(path))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (visited.Count + queue.Count >= maxDirectories) break;
                    if (!Excluded.Contains(Path.GetFileName(child))) queue.Enqueue((child, depth + 1));
                }
            }
        }
        if (candidates.Count == 0) return [];
        var best = candidates.Values.Max();
        return candidates.Where(p => p.Value == best).Select(p => p.Key)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static int Classify(string path)
    {
        // The addon manifest or its specific SavedVariables file is stronger evidence than a generic client executable.
        if (File.Exists(Path.Combine(path, "Interface", "AddOns", "ForeverBar", "ForeverBar.toc"))) return 2;
        var accounts = Path.Combine(path, "WTF", "Account");
        if (Directory.Exists(accounts) && Children(accounts).Any(a =>
            File.Exists(Path.Combine(a, "SavedVariables", "ForeverBar.lua")))) return 2;
        if ((Directory.Exists(Path.Combine(path, "WTF")) || Directory.Exists(Path.Combine(path, "Interface")) ||
             Directory.Exists(Path.Combine(path, "Data"))) &&
             GameExecutables.Any(name => File.Exists(Path.Combine(path, name)))) return 1;
        return 0;
    }

    private static string? Normalize(string? path, bool allowRemote = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(expanded) || (!allowRemote && expanded.StartsWith(@"\\", StringComparison.Ordinal))) return null;
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(expanded));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    private static IEnumerable<string> Children(string path)
    {
        // EnumerationOptions skips inaccessible folders and reparse points, including symlinks.
        try
        {
            return Directory.EnumerateDirectories(path, "*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden,
                RecurseSubdirectories = false
            }).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }
}
