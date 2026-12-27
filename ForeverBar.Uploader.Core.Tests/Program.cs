using System.Net;
using System.Text;
using ForeverBar.Uploader.Core;

const string block = "AFD2:4:YWJjZA==:END";
const string second = "AFD1:YWJjZA==";
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
var saved = """
ForeverBarCollectorDB = {
    ["code"] = "AFD2:1:YQ==:END",
}
ForeverBarUpload = {
    "AFD2:4:YWJjZA==:END", -- [1]
    [2] = "AFD1:YWJjZA==",
}
ForeverBarDB = {}
""";
var codes = SavedExports.Read(new StringReader(saved));
Check(codes.SequenceEqual([block, second]), "Only exact opaque export blocks are read.");
Check(SavedExports.Read(new StringReader("ForeverBarCollectorDB = {}\n")).Count == 0, "No unrelated data.");
Check(SavedExports.Read(new StringReader("ForeverBarUpload = {}")).Count == 0, "Empty collection.");
try
{
    SavedExports.Read(new StringReader("ForeverBarUpload = {\n    \"AFD2:4:YWJjZA==:END\",\n"));
    throw new Exception("Incomplete table accepted");
}
catch (InvalidDataException) { }

// Discovery must prefer the actual addon, handle installation roots and custom paths,
// never silently pick between equally valid clients, and honor cancellation.
var discoveryRoot = Path.Combine(Path.GetTempPath(), "foreverbar-discovery-" + Guid.NewGuid());
try
{
    var common = Path.Combine(discoveryRoot, "Blizzard", "World of Warcraft");
    var client = Path.Combine(common, "_forever_");
    var addon = Path.Combine(client, "Interface", "AddOns", "ForeverBar");
    Directory.CreateDirectory(addon);
    File.WriteAllText(Path.Combine(addon, "ForeverBar.toc"), "## Interface: 16001");
    var retail = Path.Combine(discoveryRoot, "Games", "World of Warcraft");
    Directory.CreateDirectory(Path.Combine(retail, "Data"));
    File.WriteAllText(Path.Combine(retail, "Wow.exe"), "");
    Check(InstallationDiscovery.IsValidSelection(common), "Game parent with one client is valid.");
    Check(InstallationDiscovery.Find([retail], [discoveryRoot]).SequenceEqual([client]),
        "Prefer ForeverBar and find common path on another drive.");
    var secondClient = Path.Combine(common, "_other_");
    var savedVars = Path.Combine(secondClient, "WTF", "Account", "sample", "SavedVariables");
    Directory.CreateDirectory(savedVars);
    File.WriteAllText(Path.Combine(savedVars, "ForeverBar.lua"), "ForeverBarUpload = {}");
    var multiple = InstallationDiscovery.Find([common], [discoveryRoot]);
    Check(multiple.Count == 2 && multiple.Contains(client) && multiple.Contains(secondClient), "Show multiple appropriate installations.");
    Directory.Delete(common, true);
    var custom = Path.Combine(discoveryRoot, "Custom", "Test", "My Client");
    Directory.CreateDirectory(Path.Combine(custom, "Interface", "AddOns", "ForeverBar"));
    File.WriteAllText(Path.Combine(custom, "Interface", "AddOns", "ForeverBar", "ForeverBar.toc"), "");
    Check(InstallationDiscovery.Find([], [discoveryRoot]).SequenceEqual([custom]), "Bounded fallback finds a custom directory.");
    Check(!InstallationDiscovery.IsValidSelection(Path.Combine(discoveryRoot, "missing")), "Missing saved path triggers discovery.");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try { InstallationDiscovery.Find([], [discoveryRoot], cancelled.Token); throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
}
finally { if (Directory.Exists(discoveryRoot)) Directory.Delete(discoveryRoot, true); }

var dir = Path.Combine(Path.GetTempPath(), "foreverbar-test-" + Guid.NewGuid());
try
{
    var queue = new ExportQueue(dir);
    queue.Enqueue(block);
    queue.Enqueue(block);
    Check(queue.PendingCount == 1, "Content-addressed deduplication.");
    var pending = queue.Pending().Single();
    Check(queue.Read(pending) == block, "Exact transport bytes.");
    var endpoint = new Uri("https://azeroth-forever.net/api/foreverbar/v1/upload");
    using var http = new HttpClient(new FakeHandler(async request =>
    {
        Check(request.RequestUri == endpoint && request.Method == HttpMethod.Post, "Endpoint and method.");
        Check(request.Headers.GetValues("X-ForeverBar-Uploader").Single() == "1", "Protocol version.");
        Check(request.Content?.Headers.ContentType?.MediaType == "application/octet-stream", "MIME type.");
        Check(await request.Content!.ReadAsStringAsync() == block, "Payload unchanged.");
        return new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent("{\"accepted\":true,\"sha256\":\"wrong\"}", Encoding.UTF8, "application/json")
        };
    }));
    var upload = new UploadClient(http, endpoint);
    Check((await upload.SendAsync(block, default)).Outcome == UploadOutcome.Retry, "Wrong receipt rejected.");
    Check(queue.PendingCount == 1, "Failed attempt retained.");

    using var httpSuccess = new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
        Content = new StringContent($"{{\"accepted\":true,\"sha256\":\"{ExportQueue.Hash(block)}\",\"duplicate\":true}}", Encoding.UTF8, "application/json")
    })));
    upload = new UploadClient(httpSuccess, endpoint);
    Check((await upload.SendAsync(block, default)).Outcome == UploadOutcome.Accepted, "Matching duplicate receipt accepted.");
    queue.Acknowledge(pending);
    queue.Enqueue(block);
    Check(queue.PendingCount == 0 && queue.SentCount == 1, "No resend after successful receipt.");

    queue.Enqueue(second);
    queue.Reject(queue.Pending().Single());
    Check(queue.RejectedCount == 1 && queue.PendingCount == 0, "Rejection retained.");
    queue.RetryRejected();
    Check(queue.PendingCount == 1 && queue.RejectedCount == 0, "Explicit retry restores pending.");

    using var httpRate = new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)429) {
        Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(3)) }
    })));
    var rate = await new UploadClient(httpRate, endpoint).SendAsync(second, default);
    Check(rate.Outcome == UploadOutcome.Retry && rate.RetryAfter == TimeSpan.FromMinutes(3), "Retry-After respected.");
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
Console.WriteLine("Uploader smoke tests passed.");

sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
}
