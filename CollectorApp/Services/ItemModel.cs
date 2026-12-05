﻿using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Models;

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

    [Column("condition")]
    public string? Condition { get; set; }

    [Column("category")]
    public string Category { get; set; } = string.Empty;

    [Column("image_url")]
    public string ImageUrl { get; set; } = string.Empty;

    [Column("image_urls")]
    public List<string>? ImageUrls { get; set; }

    [Column("purchase_price")]
    public decimal? PurchasePrice { get; set; }

    [Column("asking_price")]
    public decimal? AskingPrice { get; set; }

    [Column("estimated_market_price")]
    public decimal? EstimatedMarketPrice { get; set; }

    [Column("ebay_search_query")]
    public string? EbaySearchQuery { get; set; }

    [Column("last_price_sync")]
    public DateTimeOffset? LastPriceSync { get; set; }

    [Column("status")]
    public string Status { get; set; } = "AVAILABLE";

    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset? CreatedAt { get; set; }
}

public class PortfolioDataPoint
{
    public DateTime Date { get; set; }
    public decimal TotalValue { get; set; }
}