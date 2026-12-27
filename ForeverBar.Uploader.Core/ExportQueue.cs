using System.Security.Cryptography;
using System.Text;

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

    public void Acknowledge(string path)
    {
        var hash = Path.GetFileNameWithoutExtension(path);
        // Persist an empty receipt before removing data. A crash can at worst cause a safe retry.
        var marker = PathFor(hash, ".sent");
        File.WriteAllText(marker, "");
        File.Delete(path);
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
