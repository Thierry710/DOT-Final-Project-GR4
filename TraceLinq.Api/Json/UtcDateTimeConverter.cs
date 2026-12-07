using System.Text.Json;
using System.Text.Json.Serialization;

namespace TraceLinq.Api.Json;

/// <summary>
/// Every timestamp the API stores is UTC, but SQL Server hands it back with no time zone attached,
/// so it would be sent as <c>2026-12-07T09:16:00</c> and a browser would read it as local time.
/// This always writes the <c>Z</c> (<c>2026-12-07T09:16:00Z</c>) so clients can convert it correctly.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetDateTime();
        return value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        writer.WriteStringValue(utc);
    }
}
