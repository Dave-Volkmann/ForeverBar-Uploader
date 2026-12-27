using System.Text;
using System.Text.RegularExpressions;

namespace ForeverBar.Uploader.Core;

/// <summary>Reads the dedicated transport variable only. Never executes Lua or decodes AFD.</summary>
public sealed record SavedUploadBatch(string Id, IReadOnlyList<string> BlockHashes);
public sealed record SavedTransport(IReadOnlyList<string> Blocks, IReadOnlyList<SavedUploadBatch> Batches);

public static partial class SavedExports
{
    public const int MaxBlockBytes = 6 * 1024 * 1024;
    private const long MaxFileBytes = 256L * 1024 * 1024;
    private const int MaxBlocks = 2048;

    [GeneratedRegex(@"^(ForeverBarUpload|ForeverBarUploadManifest)\s*=\s*\{\s*(\})?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Opening();
    [GeneratedRegex(@"^(?:\[(\d+)\]\s*=\s*)?""(AFD[0-9]+:[A-Za-z0-9+/_:=.-]+)""\s*,?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Entry();
    [GeneratedRegex(@"^(?:\[(\d+)\]\s*=\s*)?""([0-9a-f]{32}:[1-9][0-9]{0,3})""\s*,?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ManifestEntry();
    [GeneratedRegex(@"^\}\s*;?\s*(?:--.*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Closing();

    public static IReadOnlyList<string> Read(string path) => ReadTransport(path).Blocks;
    public static IReadOnlyList<string> Read(TextReader reader) => ReadTransport(reader).Blocks;

    public static SavedTransport ReadTransport(string path)
    {
        // Never prevent the game from saving. Reject a file that changes while being read.
        var before = File.GetLastWriteTimeUtc(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (length > MaxFileBytes) throw new InvalidDataException("Speicherdatei zu groß.");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        var result = ReadTransport(reader);
        if (stream.Length != length || File.GetLastWriteTimeUtc(path) != before ||
            new FileInfo(path).Length != length)
            throw new IOException("Speicherdatei wurde gerade geändert.");
        return result;
    }

    public static SavedTransport ReadTransport(TextReader reader)
    {
        var blocks = new SortedDictionary<int, string>();
        var manifest = new SortedDictionary<int, string>();
        var table = "";
        var implicitIndex = 0;
        var foundBlocks = false;
        var foundManifest = false;
        var validManifest = true;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (table.Length == 0)
            {
                var opening = Opening().Match(line);
                if (!opening.Success) continue;
                table = opening.Groups[1].Value;
                if (table == "ForeverBarUpload")
                {
                    if (foundBlocks) throw new InvalidDataException("Mehrdeutige Exporttabelle.");
                    foundBlocks = true;
                }
                else
                {
                    if (foundManifest) validManifest = false;
                    foundManifest = true;
                }
                implicitIndex = 0;
                if (opening.Groups[2].Success) table = "";
                continue;
            }

            var trimmed = line.Trim();
            if (Closing().IsMatch(trimmed)) { table = ""; continue; }
            if (trimmed.Length == 0 || trimmed.StartsWith("--", StringComparison.Ordinal)) continue;
            var isManifest = table == "ForeverBarUploadManifest";
            var target = isManifest ? manifest : blocks;
            // Do not guess the association between explicit Lua array indices and batch tokens.
            if (isManifest && !validManifest) continue;
            var match = (isManifest ? ManifestEntry() : Entry()).Match(trimmed);
            var index = 0;
            var valid = trimmed.Length <= (isManifest ? 140 : MaxBlockBytes + 100) &&
                target.Count < MaxBlocks && match.Success && match.Groups[2].Length <= (isManifest ? 37 : MaxBlockBytes) &&
                (!match.Groups[1].Success || int.TryParse(match.Groups[1].Value, out index));
            if (valid && !match.Groups[1].Success) index = ++implicitIndex;
            if (!valid || index < 1 || index > MaxBlocks || !target.TryAdd(index, match.Groups[2].Value))
            {
                if (isManifest) { validManifest = false; continue; }
                throw new InvalidDataException("Unvollständiger oder ungültiger Exportblock.");
            }
        }
        if (table == "ForeverBarUpload") throw new InvalidDataException("Unvollständiger Export; erneute Prüfung folgt.");
        if (table.Length != 0) validManifest = false;
        if (blocks.Keys.Where((key, index) => key != index + 1).Any())
            throw new InvalidDataException("Exportblocknummern sind unvollständig.");
        var codes = blocks.Values.ToArray();
        if (!foundManifest || !validManifest || manifest.Keys.Where((key, index) => key != index + 1).Any())
            return new(codes, []);

        var batches = new List<SavedUploadBatch>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var offset = 0;
        foreach (var value in manifest.Values)
        {
            var id = value[..32];
            if (!ids.Add(id) || !int.TryParse(value[33..], out var count) || count < 1 || count > codes.Length - offset)
                return new(codes, []);
            batches.Add(new(id, codes.Skip(offset).Take(count).Select(ExportQueue.Hash).ToArray()));
            offset += count;
        }
        return new(codes, offset == codes.Length ? batches : []);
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
