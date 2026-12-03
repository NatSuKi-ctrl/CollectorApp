using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Models;

[Table("trades")]
public class TradeModel : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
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

    [Column("cash_offer_amount")]
    public decimal? CashOfferAmount { get; set; }

    [Column("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [Column("updated_at")]
    public DateTimeOffset? UpdatedAt { get; set; }
}

[Table("trade_items")]
public class TradeItemModel : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("trade_id")]
    public Guid TradeId { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("offered_by_user_id")]
    public Guid OfferedByUserId { get; set; }
}