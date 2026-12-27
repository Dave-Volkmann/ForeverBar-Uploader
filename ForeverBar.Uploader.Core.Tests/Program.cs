using System.Net;
using System.Text;
using ForeverBar.Uploader.Core;

const string block = "AFD2:4:YWJjZA==:END";
const string second = "AFD1:YWJjZA==";
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
// ClickOnce startup must use the installed application reference, not the cache exe.
Check(StartupCommand.IsClickOnce("True") && !StartupCommand.IsClickOnce(null) &&
    !StartupCommand.IsClickOnce("false"), "ClickOnce launcher environment flag.");
var startupPrograms = Path.Combine(Path.GetTempPath(), "Programs");
var startupWindows = Path.Combine(Path.GetTempPath(), "Windows");
var startupExe = Path.Combine(Path.GetTempPath(), "ForeverBar.Uploader.exe");
var startupShortcut = Path.Combine(startupPrograms, StartupCommand.Publisher, StartupCommand.Product + ".appref-ms");
var startupExplorer = Path.Combine(startupWindows, "explorer.exe");
Check(StartupCommand.Create(false, startupExe, startupPrograms, startupWindows, _ => false) ==
    $"\"{startupExe}\" --tray", "Portable startup is unchanged.");
Check(StartupCommand.Create(true, startupExe, startupPrograms, startupWindows,
    p => p == startupShortcut || p == startupExplorer) == $"\"{startupExplorer}\" \"{startupShortcut}\"",
    "ClickOnce starts through the stable Start menu link.");
Check(StartupCommand.Create(true, startupExe, startupPrograms, startupWindows, _ => false) is null,
    "Missing shortcut must never fall back to the ClickOnce cached executable.");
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

// Manifest is optional, ordered by explicit Lua indices, and never guessed.
const string id1 = "00112233445566778899aabbccddeeff";
const string id2 = "ffeeddccbbaa99887766554433221100";
var transportText = $$"""
ForeverBarUploadManifest = {
    [2] = "{{id2}}:1",
    [1] = "{{id1}}:1",
}
ForeverBarUpload = {
    [2] = "{{second}}",
    [1] = "{{block}}",
}
""";
var transport = SavedExports.ReadTransport(new StringReader(transportText));
Check(transport.Blocks.SequenceEqual([block, second]), "Explicit array indices determine exact block order.");
Check(transport.Batches.Count == 2 && transport.Batches[0].Id == id1 &&
    transport.Batches[0].BlockHashes.SequenceEqual([ExportQueue.Hash(block)]) &&
    transport.Batches[1].BlockHashes.SequenceEqual([ExportQueue.Hash(second)]), "Exact block-to-batch association.");
var malformedTransport = SavedExports.ReadTransport(new StringReader(transportText.Replace(id1 + ":1", id1 + ":2")));
Check(malformedTransport.Blocks.Count == 2 && malformedTransport.Batches.Count == 0, "Invalid manifest cannot acknowledge data.");
Check(SavedExports.ReadTransport(new StringReader(saved)).Batches.Count == 0, "Legacy exports have no cleanup metadata.");
try
{
    SavedExports.ReadTransport(new StringReader(transportText.Replace("[2] = \"" + second, "[1] = \"" + second)));
    throw new Exception("Duplicate block index accepted.");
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
    var old = await upload.SendAsync(block, default);
    Check(old.Outcome == UploadOutcome.Accepted && old.Receipt?.Duplicate == true && old.Receipt.Summary is null,
        "Old API receipt is confirmed without invented statistics.");
    const string summary = """{"submitted":{"quests":12,"items":2,"npcs":3,"instances":4,"flights":5,"stops":6,"travel":7,"merchant_offers":8},"changes":{"created":9,"enriched":10,"new_stops":2,"new_travel":3,"new_flights":4}}""";
    async Task<UploadResult> WithSummary(string stats, bool duplicate = false)
    {
        using var simulatedHttp = new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            Content = new StringContent("{\"accepted\":true,\"sha256\":\"" + ExportQueue.Hash(block) +
                "\",\"duplicate\":" + (duplicate ? "true" : "false") + ",\"summary\":" + stats + "}", Encoding.UTF8, "application/json")
        })));
        return await new UploadClient(simulatedHttp, endpoint).SendAsync(block, default);
    }
    var confirmed = await WithSummary(summary);
    Check(confirmed.Outcome == UploadOutcome.Accepted &&
        confirmed.Receipt?.Summary?.Submitted == new SubmittedCounts(12,2,3,4,5,6,7,8) &&
        confirmed.Receipt.Summary.Changes == new ChangeCounts(9,10,2,3,4), "Server statistics parsed exactly.");
    var malformed = await WithSummary(summary.Replace("\"quests\":12", "\"quests\":-1"));
    Check(malformed.Outcome == UploadOutcome.Accepted && malformed.Receipt?.Summary is null, "Invalid statistics never invented.");
    var duplicate = await WithSummary(summary.Replace("\"created\":9,\"enriched\":10,\"new_stops\":2,\"new_travel\":3,\"new_flights\":4",
        "\"created\":0,\"enriched\":0,\"new_stops\":0,\"new_travel\":0,\"new_flights\":0"), true);
    Check(duplicate.Receipt?.Duplicate == true && duplicate.Receipt.Summary?.Changes == new ChangeCounts(0,0,0,0,0), "Duplicate has no new changes.");
    queue.Acknowledge(pending, confirmed.Receipt);
    Check(new ExportQueue(dir).ConfirmedUploads().Single() == confirmed.Receipt, "Receipt survives restart.");
    Check(!File.ReadAllText(Directory.GetFiles(dir, "*.sent").Single()).Contains(block), "Receipts contain no raw export.");
    queue.Enqueue(block);
    Check(queue.PendingCount == 0 && queue.SentCount == 1, "No resend after successful receipt.");

    // Legacy marker remains counted, with unknown statistics, and is never resent.
    const string legacy = "AFD1:YWJj";
    File.WriteAllText(Path.Combine(dir, ExportQueue.Hash(legacy) + ".sent"), "");
    queue.Enqueue(legacy);
    Check(queue.SentCount == 2 && queue.PendingCount == 0 &&
        queue.ConfirmedUploads().Count(r => r.Summary is null) == 1, "Legacy receipts still deduplicate.");
    var completeBatch = new SavedUploadBatch(id1, [ExportQueue.Hash(block), ExportQueue.Hash(second)]);
    Check(ReceiptBridge.ConfirmedIds([completeBatch], queue).Count == 0, "Partially confirmed batch must not be cleared.");
    Check(ReceiptBridge.ConfirmedIds(transport.Batches, queue).SequenceEqual([id1]), "Separate confirmed batch is eligible.");
    Check(ReceiptBridge.ConfirmedIds([transport.Batches[0], new SavedUploadBatch(id1, [ExportQueue.Hash(second)])], queue).Count == 0,
        "Ambiguous account tokens cannot acknowledge either collection.");
    // Publishing the receipt changes only the dedicated local bridge; no saved data or addon code.
    var clientDir = Path.Combine(dir, "client");
    var savedFile = Path.Combine(clientDir, "WTF", "Account", "sample", "SavedVariables", "ForeverBar.lua");
    Directory.CreateDirectory(Path.GetDirectoryName(savedFile)!);
    File.WriteAllText(savedFile, transportText);
    var bridge = ReceiptBridge.ForSavedFile(savedFile)!;
    Directory.CreateDirectory(Path.GetDirectoryName(bridge)!);
    Check(!ReceiptBridge.Publish(bridge, [id1]), "Never create bridge for older addon.");
    File.WriteAllText(bridge, "unrelated");
    Check(!ReceiptBridge.Publish(bridge, [id1]) && File.ReadAllText(bridge) == "unrelated", "Do not replace unrelated files.");
    File.WriteAllText(bridge, ReceiptBridge.Marker + "\nForeverBarUploadReceipts = {}\n");
    Check(ReceiptBridge.Publish(bridge, ReceiptBridge.ConfirmedIds(transport.Batches, queue)), "Confirmed receipt published.");
    Check(File.ReadAllText(bridge).Contains("if ForeverBarClientSupported == false then return end") &&
        File.ReadAllText(bridge).Contains(id1) && !File.ReadAllText(bridge).Contains(id2) &&
        File.ReadAllText(savedFile) == transportText, "Only confirmed token in bridge; source untouched.");
    Check(!ReceiptBridge.Publish(bridge, ["invalid-token"]), "Only safe hex token literals.");
    queue.Enqueue(second);
    queue.Reject(queue.Pending().Single());
    Check(queue.RejectedCount == 1 && queue.PendingCount == 0, "Rejection retained.");
    Check(ReceiptBridge.ConfirmedIds([completeBatch], queue).Count == 0, "Rejected block never confirms a batch.");
    queue.RetryRejected();
    Check(queue.PendingCount == 1 && queue.RejectedCount == 0, "Explicit retry restores pending.");

    using var httpRate = new HttpClient(new FakeHandler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)429) {
        Headers = { RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(3)) }
    })));
    var rate = await new UploadClient(httpRate, endpoint).SendAsync(second, default);
    Check(rate.Outcome == UploadOutcome.Retry && rate.RetryAfter == TimeSpan.FromMinutes(3), "Retry-After respected.");
    Check(ReceiptBridge.ConfirmedIds([completeBatch], queue).Count == 0, "Retry never confirms a batch.");
    queue.Acknowledge(queue.Pending().Single());
    Check(ReceiptBridge.ConfirmedIds([completeBatch], new ExportQueue(dir)).SequenceEqual([id1]), "All parts confirmed across restart.");
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
Console.WriteLine("Uploader smoke tests passed.");

sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
}
