using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ForeverBar.Uploader.Core;

public enum UploadOutcome { Accepted, Rejected, Retry }
public sealed record UploadResult(UploadOutcome Outcome, string Message, TimeSpan? RetryAfter = null, UploadReceipt? Receipt = null);

public sealed class UploadClient(HttpClient client, Uri endpoint)
{
    public async Task<UploadResult> SendAsync(string code, CancellationToken cancellationToken)
    {
        if (endpoint.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("HTTPS erforderlich.");
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromMinutes(2));
        cancellationToken = requestTimeout.Token;
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Add("X-ForeverBar-Uploader", "1");
        request.Content = new ByteArrayContent(Encoding.ASCII.GetBytes(code));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var status = (int)response.StatusCode;
        if (status is 413 or 422)
            return new(UploadOutcome.Rejected, $"Server lehnt Exportblock ab (HTTP {status}).");
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var seconds = response.Headers.RetryAfter?.Delta ??
                (response.Headers.RetryAfter?.Date is DateTimeOffset date ? date - DateTimeOffset.UtcNow : TimeSpan.FromMinutes(1));
            return new(UploadOutcome.Retry, $"Upload nicht bestätigt (HTTP {status}).",
                TimeSpan.FromSeconds(Math.Clamp(seconds.TotalSeconds, 60, 86400)));
        }
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
            return new(UploadOutcome.Retry, "Keine gültige Importbestätigung.");
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var body = new MemoryStream();
            var buffer = new byte[4096];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
            {
                if (body.Length + read > 16384) return new(UploadOutcome.Retry, "Importbestätigung zu groß.");
                body.Write(buffer, 0, read);
            }
            using var json = JsonDocument.Parse(body.ToArray());
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("accepted", out var accepted) && accepted.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("sha256", out var sha) && sha.ValueKind == JsonValueKind.String &&
                string.Equals(sha.GetString(), ExportQueue.Hash(code), StringComparison.OrdinalIgnoreCase))
                return new(UploadOutcome.Accepted, "Import bestätigt.", Receipt: UploadReceipt.FromResponse(root));
        }
        catch (JsonException) { }
        return new(UploadOutcome.Retry, "Keine passende Importbestätigung.");
    }
}
