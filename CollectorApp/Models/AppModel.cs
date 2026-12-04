﻿﻿using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Models;

[Table("profiles")]
public class UserProfile : BaseModel
{
    [PrimaryKey("user_id", false)]
    public string Id { get; set; } = string.Empty;

    [Column("username")]
    public string Username { get; set; } = string.Empty;

    [Column("location")]
    public string? Location { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}

[Table("items")]
public class CollectorItem : BaseModel
{
    [PrimaryKey("id", false)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Column("user_id")]
    public string UserId { get; set; } = string.Empty;

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("description")]
    public string? Description { get; set; }

    [Column("category")]
    public string Category { get; set; } = string.Empty;

    [Column("image_url")]
    public string ImageUrl { get; set; } = string.Empty;

    [Column("image_urls")]
    public List<string> ImageUrls { get; set; } = new();

    [Column("purchase_price")]
    public decimal? PurchasePrice { get; set; }

    [Column("estimated_market_price")]
    public decimal? EstimatedMarketPrice { get; set; }

    [Column("ebay_search_query")]
    public string? EbaySearchQuery { get; set; }

    [Column("status")]
    public string Status { get; set; } = "AVAILABLE";

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}

[Table("price_history")]
public class PriceHistory : BaseModel
{
    [PrimaryKey("id", true)]
    public long Id { get; set; }

    [Column("item_id")]
    public string ItemId { get; set; } = string.Empty;

    [Column("price")]
    public decimal Price { get; set; }

    [Column("recorded_at")]
    public DateTime RecordedAt { get; set; }
}