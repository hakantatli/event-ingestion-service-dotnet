using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace EventIngestion.Api.Models;

public record Event
{
    [JsonPropertyName("event_name")]
    public string EventName { get; init; } = string.Empty;

    [JsonPropertyName("user_id")]
    public string UserId { get; init; } = string.Empty;

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; init; } // Unix seconds

    [JsonPropertyName("channel")]
    public string? Channel { get; init; }

    [JsonPropertyName("campaign_id")]
    public string? CampaignId { get; init; }

    [JsonPropertyName("tags")]
    public List<string>? Tags { get; init; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, object>? Metadata { get; init; }

    // ClickHouse specific fields
    public string? EventId { get; set; }
    public DateTime? EventDateTime { get; set; }
    public Dictionary<string, string>? NormalizedMetadata { get; set; }
    public DateTime InsertedAt { get; set; } = DateTime.UtcNow;

    public void Normalize()
    {
        // Generate EventId: MD5(event_name|user_id|timestamp)
        var rawId = $"{EventName}|{UserId}|{Timestamp}";
        using var md5 = MD5.Create();
        var hash = md5.ComputeHash(Encoding.UTF8.GetBytes(rawId));
        EventId = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();

        // Convert Unix timestamp to DateTime
        EventDateTime = DateTimeOffset.FromUnixTimeSeconds(Timestamp).DateTime;

        // Normalize Metadata to Map(String, String)
        NormalizedMetadata = new Dictionary<string, string>();
        if (Metadata != null)
        {
            foreach (var kvp in Metadata)
            {
                NormalizedMetadata[kvp.Key] = kvp.Value?.ToString() ?? string.Empty;
            }
        }
    }
}
