using System.Text;
using System.Text.RegularExpressions;

namespace ForeverBar.Uploader.Core;

/// <summary>Reads the dedicated transport variable only. Never executes Lua or decodes AFD.</summary>
public static partial class SavedExports
{
    public const int MaxBlockBytes = 6 * 1024 * 1024;
    private const long MaxFileBytes = 256L * 1024 * 1024;
    private const int MaxBlocks = 2048;

    [GeneratedRegex(@"^ForeverBarUpload\s*=\s*\{\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Opening();
    [GeneratedRegex(@"^(?:\[\d+\]\s*=\s*)?""(AFD[0-9]+:[A-Za-z0-9+/_:=.-]+)""\s*,?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Entry();
    [GeneratedRegex(@"^\}\s*;?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Closing();

    public static IReadOnlyList<string> Read(string path)
    {
        // Never prevent the game from saving. Reject a file that changes while being read.
        var before = File.GetLastWriteTimeUtc(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > MaxFileBytes) throw new InvalidDataException("Speicherdatei zu groß.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        var result = Read(reader);
        if (stream.Length != length || File.GetLastWriteTimeUtc(path) != before ||
            new FileInfo(path).Length != length)
            throw new IOException("Speicherdatei wurde gerade geändert.");
        return result;
    }

    public static IReadOnlyList<string> Read(TextReader reader)
    {
        var result = new List<string>();
        var inTable = false;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (!inTable)
            {
                if (line == "ForeverBarUpload = {}") return result;
                if (Opening().IsMatch(line)) inTable = true;
                continue;
            }

            var trimmed = line.Trim();
            if (Closing().IsMatch(trimmed)) return result;
            if (trimmed.Length == 0 || trimmed.StartsWith("--", StringComparison.Ordinal)) continue;
            if (trimmed.Length > MaxBlockBytes + 100 || result.Count >= MaxBlocks)
                throw new InvalidDataException("Exportblock zu groß.");
            var match = Entry().Match(trimmed);
            if (!match.Success || match.Groups[1].Length > MaxBlockBytes)
                throw new InvalidDataException("Unvollständiger oder ungültiger Exportblock.");
            result.Add(match.Groups[1].Value);
        }
        if (inTable) throw new InvalidDataException("Unvollständiger Export; erneute Prüfung folgt.");
        return result;
    }

    public static IReadOnlyList<string> FindFiles(string root)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return result;
        var candidates = new List<string> { root };
        candidates.AddRange(Directory.EnumerateDirectories(root));
        foreach (var candidate in candidates)
        {
            var accounts = Path.Combine(candidate, "WTF", "Account");
            if (!Directory.Exists(accounts)) continue;
            foreach (var account in Directory.EnumerateDirectories(accounts))
            {
                var file = Path.Combine(account, "SavedVariables", "ForeverBar.lua");
                if (File.Exists(file)) result.Add(file);
            }
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
