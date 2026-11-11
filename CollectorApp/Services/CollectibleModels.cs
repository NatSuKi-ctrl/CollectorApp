using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

[Table("items")]
public class ItemModel : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("description")]
    public string? Description { get; set; }

    [Column("category")]
    public string Category { get; set; } = string.Empty;

    [Column("image_url")]
    public string ImageUrl { get; set; } = string.Empty;

    [Column("purchase_price")]
    public decimal? PurchasePrice { get; set; }

    [Column("estimated_market_price")]
    public decimal? EstimatedMarketPrice { get; set; }

    [Column("status")]
    public string Status { get; set; } = "AVAILABLE";

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }
}

[Table("price_history")]
public class PriceHistoryModel : BaseModel
{
    [PrimaryKey("id", true)]
    public long Id { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("price")]
    public decimal Price { get; set; }

    [Column("recorded_at")]
    public DateTimeOffset RecordedAt { get; set; }
}

public class PortfolioDataPoint
{
    public DateTime Date { get; set; }
    public decimal TotalValue { get; set; }
}