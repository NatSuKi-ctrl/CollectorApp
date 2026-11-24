using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Models;

public sealed class FlexibleStringConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString() ?? string.Empty,
            JsonTokenType.Number => reader.TryGetInt64(out var l)
                ? l.ToString(CultureInfo.InvariantCulture)
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => string.Empty,
            _ => string.Empty
        };
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value ?? string.Empty);
    }
}

[Table("price_history")]
public sealed class PriceHistoryModel : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    [JsonPropertyName("id")]
    [JsonConverter(typeof(FlexibleStringConverter))]
    public string Id { get; set; } = string.Empty;

    [Column("item_id")]
    [JsonPropertyName("item_id")]
    public Guid ItemId { get; set; }

    [Column("user_id")]
    [JsonPropertyName("user_id")]
    public Guid UserId { get; set; }

    [Column("old_market_price")]
    [JsonPropertyName("old_market_price")]
    public decimal? OldMarketPrice { get; set; }

    [Column("new_market_price")]
    [JsonPropertyName("new_market_price")]
    public decimal? NewMarketPrice { get; set; }

    [Column("price_delta")]
    [JsonPropertyName("price_delta")]
    public decimal? PriceDelta { get; set; }

    [Column("is_price_drop")]
    [JsonPropertyName("is_price_drop")]
    public bool IsPriceDrop { get; set; }

    [Column("source")]
    [JsonPropertyName("source")]
    public string Source { get; set; } = "sync";

    [Column("recorded_at")]
    [JsonPropertyName("recorded_at")]
    public DateTimeOffset RecordedAt { get; set; }
}