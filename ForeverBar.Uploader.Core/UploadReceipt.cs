using System.Text.Json;

namespace ForeverBar.Uploader.Core;

public sealed record SubmittedCounts(int Quests, int Items, int Npcs, int Instances, int Flights,
    int Stops, int Travel, int MerchantOffers);
public sealed record ChangeCounts(int Created, int Enriched, int NewStops, int NewTravel, int NewFlights);
public sealed record UploadSummary(SubmittedCounts Submitted, ChangeCounts Changes);
public sealed record UploadReceipt(DateTimeOffset ConfirmedAt, bool? Duplicate, UploadSummary? Summary)
{
    internal static UploadReceipt FromResponse(JsonElement root)
    {
        bool? duplicate = root.TryGetProperty("duplicate", out var d) ? d.ValueKind switch
        { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
        UploadSummary? summary = null;
        if (root.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.Object &&
            s.TryGetProperty("submitted", out var submitted) && submitted.ValueKind == JsonValueKind.Object &&
            s.TryGetProperty("changes", out var changes) && changes.ValueKind == JsonValueKind.Object)
        {
            if (Counts(submitted, ["quests", "items", "npcs", "instances", "flights", "stops", "travel", "merchant_offers"]) is { } a &&
                Counts(changes, ["created", "enriched", "new_stops", "new_travel", "new_flights"]) is { } b &&
                (duplicate != true || b.All(n => n == 0)))
                summary = new(new(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]),
                              new(b[0], b[1], b[2], b[3], b[4]));
        }
        return new(DateTimeOffset.UtcNow, duplicate, summary);
    }

    private static int[]? Counts(JsonElement element, string[] keys)
    {
        var result = new int[keys.Length];
        for (var i = 0; i < keys.Length; i++)
            if (!element.TryGetProperty(keys[i], out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetInt32(out result[i]) || result[i] < 0) return null;
        return result;
    }
}
