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

    [Column("asking_price")]
    public decimal? AskingPrice { get; set; } // Marketplace seller price

    [Column("estimated_market_price")]
    public decimal? EstimatedMarketPrice { get; set; } // Automated portfolio fair market value

    [Column("ebay_search_query")]
    public string? EbaySearchQuery { get; set; } // Query used for RapidAPI background tracker

    [Column("last_price_sync")]
    public DateTimeOffset? LastPriceSync { get; set; } // Timestamp of last automated market sync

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