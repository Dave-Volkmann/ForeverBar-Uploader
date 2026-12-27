using System.Text;

namespace ForeverBar.Uploader.Core;

/// <summary>Publishes local, non-executable-data-only batch confirmations. Never writes SavedVariables.</summary>
public static class ReceiptBridge
{
    public const string FileName = "ForeverBarUploadReceipts.lua";
    public const string Marker = "-- ForeverBar Uploader receipt bridge v1";

    // <client>/WTF/Account/<account>/SavedVariables/ForeverBar.lua
    public static string? ForSavedFile(string savedFile)
    {
        var saved = Directory.GetParent(Path.GetFullPath(savedFile));
        var account = saved?.Parent;
        var accounts = account?.Parent;
        var wtf = accounts?.Parent;
        var client = wtf?.Parent;
        if (saved?.Name != "SavedVariables" || accounts?.Name != "Account" || wtf?.Name != "WTF" ||
            client is null || Path.GetFileName(savedFile) != "ForeverBar.lua") return null;
        return Path.Combine(client.FullName, "Interface", "AddOns", "ForeverBar", FileName);
    }

    // Reject ambiguous tokens across accounts; never acknowledge a partially confirmed batch.
    // A previous exact-hash confirmation (including legacy .sent markers) is sufficient.
    public static IReadOnlyList<string> ConfirmedIds(IEnumerable<SavedUploadBatch> batches, ExportQueue queue) =>
        batches.GroupBy(batch => batch.Id, StringComparer.Ordinal)
            .Where(group => ValidId(group.Key) && group.First().BlockHashes.Count > 0 &&
                group.All(batch => batch.BlockHashes.SequenceEqual(group.First().BlockHashes)) &&
                group.First().BlockHashes.All(queue.IsConfirmed))
            .Select(group => group.Key).Order(StringComparer.Ordinal).ToArray();

    public static bool Publish(string path, IReadOnlyList<string> confirmedIds)
    {
        // Only update the bridge shipped by the addon, never create it for an old installation.
        if (!File.Exists(path) || Path.GetFileName(path) != FileName ||
            !confirmedIds.All(ValidId) || confirmedIds.Count > 16384) return false;
        for (var dir = new FileInfo(path).Directory; dir is not null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        var info = new FileInfo(path);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length > 1024 * 1024) return false;
        var before = File.ReadAllText(path);
        if (!before.StartsWith(Marker + "\n", StringComparison.Ordinal) &&
            !before.StartsWith(Marker + "\r\n", StringComparison.Ordinal)) return false;
        // Only strictly validated hex literals enter Lua; no data from the website is executed.
        var content = Marker + "\n-- Generated locally; do not edit.\nif ForeverBarClientSupported == false then return end\nForeverBarUploadReceipts = {\n" +
            string.Concat(confirmedIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(id => $"    [\"{id}\"] = true,\n")) + "}\n";
        if (before == content) return true;
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content, new UTF8Encoding(false));
            // Same-directory atomic replacement. If locked by the game/antivirus, retry later.
            File.Move(temp, path, true);
            return true;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static bool ValidId(string id) => id.Length == 32 &&
        id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
