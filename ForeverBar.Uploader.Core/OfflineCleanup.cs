using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ForeverBar.Uploader.Core;

public enum CleanupResult { NoSnapshot, WaitingForUpload, Deferred, Cleaned }

/// <summary>Clears only collections explicitly authorized by the addon in the
/// same complete logout save as their final transport blocks. No Lua evaluation.
/// The game must be stopped; every block must have an exact server receipt.
/// All unrelated SavedVariables and unexported collections remain untouched.</summary>
public static partial class OfflineCleanup
{
    private const long MaxFileBytes = 256L * 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly string[] ExportKinds = ["items", "npcs", "quests", "instances", "flights", "travel", "stops"];
    public const string BackupSuffix = ".uploader-backup";

    [GeneratedRegex(@"^[0-9]{1,20}:[A-Za-z]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex CollectionKey();

    public static CleanupResult TryClean(string savedFile, ExportQueue queue, Func<bool> gameStopped,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!gameStopped()) return CleanupResult.Deferred;
        if (!SafeSavedFile(savedFile)) return CleanupResult.Deferred;
        var path = Path.GetFullPath(savedFile);
        var backup = path + BackupSuffix;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaxFileBytes || DateTime.UtcNow - info.LastWriteTimeUtc < TimeSpan.FromSeconds(2))
                return CleanupResult.Deferred;

            // Readers are allowed, but ordinary writers are excluded during verification.
            // Delete sharing is required for the atomic Windows replacement below.
            using var original = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (original.Length != info.Length || original.Length > MaxFileBytes) return CleanupResult.Deferred;
            var digest = SHA256.HashData(original);
            original.Position = 0;
            using var reader = new StreamReader(original, Utf8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var source = reader.ReadToEnd();
            var result = Prepare(source, queue, out var updated);
            if (result != CleanupResult.Cleaned) return result;

            token.ThrowIfCancellationRequested();
            if (!gameStopped()) return CleanupResult.Deferred;
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(output, Utf8, leaveOpen: true))
                    writer.Write(updated);
                output.Flush(flushToDisk: true);
            }

            // Do not rely on cached exports or timestamps alone. Re-open the
            // actual pathname after the HTTP transfer and compare its full bytes.
            // A replaced/changed file requires another complete upload cycle.
            if (!SafeSavedFile(path) || !gameStopped()) return CleanupResult.Deferred;
            using var latest = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (latest.Length != original.Length || !SHA256.HashData(latest).AsSpan().SequenceEqual(digest))
                return CleanupResult.Deferred;

            token.ThrowIfCancellationRequested();
            if (!gameStopped()) return CleanupResult.Deferred;
            // Atomic same-volume replacement, with the original as a local
            // recovery backup. Never truncate the original or edit other files.
            File.Replace(temp, path, backup);
            return CleanupResult.Cleaned;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            DecoderFallbackException or EncoderFallbackException or NotSupportedException)
        {
            return CleanupResult.Deferred;
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool SafeSavedFile(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            path = Path.GetFullPath(path);
            if (OperatingSystem.IsWindows() &&
                new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable)) return false;
            var file = new FileInfo(path);
            var saved = file.Directory;
            var accounts = saved?.Parent?.Parent;
            var wtf = accounts?.Parent;
            if (!file.Exists || !file.Name.Equals("ForeverBar.lua", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(saved?.Name, "SavedVariables", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(accounts?.Name, "Account", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(wtf?.Name, "WTF", StringComparison.OrdinalIgnoreCase) || wtf?.Parent is null)
                return false;
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            for (var dir = saved; dir is not null; dir = dir.Parent)
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            var backup = new FileInfo(path + BackupSuffix);
            if (backup.Exists && (backup.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (Directory.Exists(backup.FullName)) return false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return false; }
    }

    /// <summary>Produce a surgical replacement, without interpreting Lua code.
    /// The v2 marker is set only by a successful final export in ForeverBar 1.6.11+.
    /// Older files, failed saves, malformed manifests and partial acks are never edited.</summary>
    internal static CleanupResult Prepare(string source, ExportQueue queue, out string? updated)
    {
        updated = null;
        if (!source.Contains("ForeverBarUploadCleanup", StringComparison.Ordinal)) return CleanupResult.NoSnapshot;
        var doc = new SavedVariableDocument(source);
        var vars = doc.Assignments();
        if (!vars.TryGetValue("ForeverBarUploadCleanup", out var marker) || doc.Text(marker) == "nil")
            return CleanupResult.NoSnapshot;
        if (!vars.TryGetValue("ForeverBarCollectorDB", out var collector) ||
            !vars.TryGetValue("ForeverBarUpload", out var blocks) ||
            !vars.TryGetValue("ForeverBarUploadManifest", out var manifest)) return CleanupResult.Deferred;
        var authorization = doc.PlainString(marker);
        if (!authorization.StartsWith("v2:", StringComparison.Ordinal)) return CleanupResult.NoSnapshot;

        // Only the two actual top-level transport tables are read, never
        // text mimicking an assignment inside another value or comment.
        var transport = SavedExports.ReadTransport(new StringReader(
            "ForeverBarUpload = " + doc.Text(blocks) + "\nForeverBarUploadManifest = " + doc.Text(manifest)));
        if (transport.Blocks.Count == 0 || transport.Batches.Count == 0 ||
            authorization != "v2:" + string.Join(":", transport.Batches.Select(batch => batch.Id)))
            return CleanupResult.Deferred;
        var db = doc.NamedFields(collector);
        if (!db.TryGetValue("enabled", out var enabled) || doc.Text(enabled) != "true" ||
            !db.TryGetValue("sets", out var sets) || !db.TryGetValue("uploadManifest", out var privateManifest))
            return CleanupResult.Deferred;
        var entries = doc.ArrayFields(privateManifest);
        if (entries.Length != transport.Batches.Count) return CleanupResult.Deferred;

        var storedSets = doc.NamedFields(sets);
        var selected = new HashSet<string>(StringComparer.Ordinal);
        var replacements = new List<(SavedVariableDocument.Slice Slice, string Value)>();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = doc.NamedFields(entries[i]);
            if (entry.Count != 3 || !entry.TryGetValue("key", out var keyValue) ||
                !entry.TryGetValue("id", out var idValue) || !entry.TryGetValue("count", out var countValue))
                return CleanupResult.Deferred;
            var key = doc.PlainString(keyValue);
            var batch = transport.Batches[i];
            if (!CollectionKey().IsMatch(key) || !selected.Add(key) ||
                doc.PlainString(idValue) != batch.Id || doc.PositiveInteger(countValue) != batch.BlockHashes.Count ||
                !storedSets.TryGetValue(key, out var storedSet)) return CleanupResult.Deferred;

            var fields = doc.NamedFields(storedSet);
            if (!fields.TryGetValue("build", out var build) || !fields.TryGetValue("locale", out var locale) ||
                doc.PlainString(build) + ":" + doc.PlainString(locale) != key ||
                !ExportKinds.Any(kind => fields.TryGetValue(kind, out var value) && doc.Fields(value).Count > 0))
                return CleanupResult.Deferred;
            replacements.Add((storedSet, "nil"));
        }
        // A nonempty collection absent from the successful snapshot is
        // unexpected. Preserve the whole file instead of making assumptions.
        foreach (var (key, storedSet) in storedSets)
        {
            if (selected.Contains(key)) continue;
            var fields = doc.NamedFields(storedSet);
            if (ExportKinds.Any(kind => fields.TryGetValue(kind, out var value) && doc.Fields(value).Count > 0))
                return CleanupResult.Deferred;
        }

        // All blocks of the complete final account snapshot must be confirmed.
        // Partial/rejected/missing uploads never permit a write, even if another
        // batch in the same file has already been confirmed.
        if (transport.Batches.Any(batch => !batch.BlockHashes.All(queue.IsConfirmed)))
            return CleanupResult.WaitingForUpload;

        replacements.Add((privateManifest, "nil"));
        if (db.TryGetValue("storageWarning", out var warning)) replacements.Add((warning, "nil"));
        replacements.Add((blocks, "{}"));
        replacements.Add((manifest, "{}"));
        replacements.Add((marker, "nil"));
        // Literal value spans only: preserve every unrelated assignment,
        // table entry, comment, string, encoding and line ending.
        var output = new StringBuilder(Math.Min(source.Length, 1024 * 1024));
        var cursor = 0;
        foreach (var (slice, value) in replacements.OrderBy(part => part.Slice.Start))
        {
            if (slice.Start < cursor || slice.End > source.Length) return CleanupResult.Deferred;
            output.Append(source, cursor, slice.Start - cursor);
            output.Append(value);
            cursor = slice.End;
        }
        output.Append(source, cursor, source.Length - cursor);
        updated = output.ToString();
        return CleanupResult.Cleaned;
    }
}
