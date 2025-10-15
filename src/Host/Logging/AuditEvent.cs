using System.Text.Json.Serialization;

namespace Host.Logging;

public sealed class AuditEvent
{
    [JsonPropertyName("ts")]
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("type")]
    public string EventType { get; init; } = ""; // verify_ok, verify_failed, swap_attempt, swap_success, swap_failed

    [JsonPropertyName("id")]
    public string? ManifestId { get; init; }

    [JsonPropertyName("kid")]
    public string? Kid { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }

    [JsonPropertyName("result")]
    public string? Result { get; init; } // ok / fail

    [JsonPropertyName("reason")]
    public string? Reason { get; init; }

    [JsonPropertyName("old")]
    public string? OldProvider { get; init; }

    [JsonPropertyName("@new")]
    public string? NewProvider { get; init; }

    [JsonPropertyName("duration_ms")]
    public int? DurationMs { get; init; }

    [JsonPropertyName("source")]
    public string? Source { get; init; } // "cli" or "internal"
}
