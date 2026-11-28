using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Models;

[Table("item_messages")]
public sealed class ItemMessageModel : BaseModel
{
    [PrimaryKey("id", false)]
    [Column("id")]
    public Guid Id { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("buyer_id")]
    public Guid BuyerId { get; set; }

    [Column("seller_id")]
    public Guid SellerId { get; set; }

    [Column("sender_id")]
    public Guid SenderId { get; set; }

    [Column("body")]
    public string Body { get; set; } = string.Empty;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}