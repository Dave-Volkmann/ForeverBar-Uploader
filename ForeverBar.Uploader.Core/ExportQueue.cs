using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ForeverBar.Uploader.Core;

/// <summary>Persistent, content-addressed outbox; only matching receipts remove a pending block.</summary>
public sealed class ExportQueue(string directory)
{
    public string DirectoryPath { get; } = directory;

    public static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code))).ToLowerInvariant();

    public void Enqueue(string code)
    {
        Directory.CreateDirectory(DirectoryPath);
        var hash = Hash(code);
        var pending = PathFor(hash, ".pending");
        if (File.Exists(PathFor(hash, ".sent")) || File.Exists(PathFor(hash, ".rejected")) || File.Exists(pending)) return;
        var temp = PathFor(hash, ".tmp");
        File.WriteAllText(temp, code, new UTF8Encoding(false));
        File.Move(temp, pending, false);
    }

    public IEnumerable<string> Pending() => Files("*.pending").OrderBy(File.GetLastWriteTimeUtc);
    public int PendingCount => Files("*.pending").Length;
    public int RejectedCount => Files("*.rejected").Length;
    public bool IsConfirmed(string hash) => hash.Length == 64 &&
        hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') &&
        File.Exists(PathFor(hash, ".sent"));
    public int SentCount => Files("*.sent").Length;
    public DateTime? LastReceipt => Files("*.sent").Select(File.GetLastWriteTimeUtc)
        .OrderByDescending(t => t).Select(t => (DateTime?)t).FirstOrDefault();

    public string Read(string path)
    {
        if (new FileInfo(path).Length > SavedExports.MaxBlockBytes) throw new InvalidDataException();
        var code = File.ReadAllText(path, Encoding.ASCII);
        if (Hash(code) != Path.GetFileNameWithoutExtension(path)) throw new InvalidDataException("Export-Prüfsumme stimmt nicht.");
        return code;
    }

    public void Acknowledge(string path, UploadReceipt? receipt = null)
    {
        var hash = Path.GetFileNameWithoutExtension(path);
        // Commit the receipt before removing the pending block. Preserve any previous confirmation.
        var marker = PathFor(hash, ".sent");
        if (!File.Exists(marker))
        {
            var temp = PathFor(hash, ".sent.tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(receipt ?? new UploadReceipt(DateTimeOffset.UtcNow, null, null)), new UTF8Encoding(false));
            File.Move(temp, marker, false);
        }
        File.Delete(path);
    }

    public IReadOnlyList<UploadReceipt> ConfirmedUploads(int limit = 100) =>
        Files("*.sent").OrderByDescending(File.GetLastWriteTimeUtc).Take(Math.Max(0, limit))
            .Select(ReadReceipt).ToArray();

    private static UploadReceipt ReadReceipt(string marker)
    {
        var fallback = new UploadReceipt(new DateTimeOffset(File.GetLastWriteTimeUtc(marker)), null, null);
        try
        {
            var length = new FileInfo(marker).Length;
            if (length == 0 || length > 16384) return fallback;
            var receipt = JsonSerializer.Deserialize<UploadReceipt>(File.ReadAllText(marker));
            if (receipt is null || receipt.ConfirmedAt == default) return fallback;
            if (receipt.Summary is { } s && (s.Submitted is null || s.Changes is null ||
                new[] { s.Submitted.Quests, s.Submitted.Items, s.Submitted.Npcs, s.Submitted.Instances, s.Submitted.Flights,
                    s.Submitted.Stops, s.Submitted.Travel, s.Submitted.MerchantOffers, s.Changes.Created,
                    s.Changes.Enriched, s.Changes.NewStops, s.Changes.NewTravel, s.Changes.NewFlights }.Any(n => n < 0)))
                return receipt with { Summary = null };
            return receipt;
        }
        catch (JsonException) { return fallback; }
        catch (IOException) { return fallback; }
        catch (UnauthorizedAccessException) { return fallback; }
    }

    public void Reject(string path) => File.Move(path, Path.ChangeExtension(path, ".rejected"), true);
    public void RetryRejected()
    {
        foreach (var path in Files("*.rejected"))
            File.Move(path, Path.ChangeExtension(path, ".pending"), true);
    }

    private string PathFor(string hash, string suffix) => Path.Combine(DirectoryPath, hash + suffix);
    private string[] Files(string pattern) => Directory.Exists(DirectoryPath) ? Directory.GetFiles(DirectoryPath, pattern) : [];
}
