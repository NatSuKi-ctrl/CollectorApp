﻿using Supabase.Postgrest.Attributes;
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

[Table("price_history")]
public class PriceHistoryModel : BaseModel
{
    [PrimaryKey("id", true)]
    public long Id { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("price")]
    public decimal Price { get; set; }

    [Column("recorded_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset? RecordedAt { get; set; }
}

public class PortfolioDataPoint
{
    public DateTime Date { get; set; }
    public decimal TotalValue { get; set; }
}

[Table("profiles")]
public class ProfileModel : BaseModel
{
    [PrimaryKey("user_id", false)]
    public Guid UserId { get; set; }

    [Column("username")]
    public string Username { get; set; } = string.Empty;

    [Column("email")]
    public string Email { get; set; } = string.Empty;

    [Column("location")]
    public string? Location { get; set; }

    [Column("role")]
    public string Role { get; set; } = "buyer";

    [Column("bio")]
    public string? Bio { get; set; }

    [Column("favorite_categories")]
    public string[] FavoriteCategories { get; set; } = Array.Empty<string>();

    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset? CreatedAt { get; set; }
}

[Table("trades")]
public class TradeModel : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("proposer_id")]
    public Guid ProposerId { get; set; }

    [Column("receiver_id")]
    public Guid ReceiverId { get; set; }

    [Column("meetup_location")]
    public string? MeetupLocation { get; set; }

    [Column("meetup_time")]
    public DateTimeOffset? MeetupTime { get; set; }

    [Column("status")]
    public string Status { get; set; } = "PENDING";

    [Column("created_at", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public DateTimeOffset? CreatedAt { get; set; }
}

[Table("trade_items")]
public class TradeItemModel : BaseModel
{
    [PrimaryKey("id", false)]
    public Guid Id { get; set; }

    [Column("trade_id")]
    public Guid TradeId { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("offered_by_user_id")]
    public Guid OfferedByUserId { get; set; }
}

public class ProfileService
{
    private readonly Supabase.Client _supabase;

    public ProfileService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public async Task<ProfileModel?> GetCurrentProfileAsync()
    {
        var userIdStr = _supabase.Auth.CurrentSession?.User?.Id ?? _supabase.Auth.CurrentUser?.Id;
        if (!Guid.TryParse(userIdStr, out var userId))
            return null;

        var response = await _supabase
            .From<ProfileModel>()
            .Where(p => p.UserId == userId)
            .Single();

        return response;
    }

    public async Task<ProfileModel?> UpdateProfileAsync(
        Guid userId,
        string username,
        string? location,
        string? bio,
        string[] favoriteCategories)
    {
        var updated = await _supabase
            .From<ProfileModel>()
            .Where(p => p.UserId == userId)
            .Set(p => p.Username, username)
            .Set(p => p.Location, location)
            .Set(p => p.Bio, bio)
            .Set(p => p.FavoriteCategories, favoriteCategories)
            .Update();

        return updated.Models.FirstOrDefault();
    }
}