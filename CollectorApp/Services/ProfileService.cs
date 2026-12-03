#pragma warning disable CS8603 // Supabase .Set(...) calls trigger harmless null warnings

using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Services;

// ---------- What the pages receive ----------

public class ProfileData
{
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string AvatarUrl { get; set; } = string.Empty;
    public List<string> FavoriteCategories { get; set; } = new();
    public string Role { get; set; } = "buyer";
    public DateTime? MemberSince { get; set; }
    public string ApprovalStatus { get; set; } = "APPROVED";
    public bool IsSuspended { get; set; } = false;
}

public record RecentItem(string Title, DateTime? AddedAt);

public class ProfileStats
{
    public int ItemCount { get; set; }
    public int ListedCount { get; set; }
    public decimal TotalValue { get; set; }
    public List<RecentItem> Recent { get; set; } = new();
}

// ---------- Activity feed ----------

public enum ActivityKind
{
    ItemAdded,
    PriceUp,
    PriceDown,
    Trade
}

public class ActivityEntry
{
    public ActivityKind Kind { get; set; }

    // Always UTC
    public DateTime When { get; set; }

    // The item (for trades: the item being asked for)
    public string ItemTitle { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }

    // Items: NewPrice is the current estimated value. Price changes: old and new price (USD).
    public decimal? OldPrice { get; set; }
    public decimal? NewPrice { get; set; }

    // Trades
    public string Counterparty { get; set; } = string.Empty;
    public bool IsIncoming { get; set; }
    public bool IsCash { get; set; }
    public string OfferedTitles { get; set; } = string.Empty;
    public string TradeStatus { get; set; } = "PENDING";
}

// ---------- Database rows (kept in this file so they don't clash with your other models) ----------

// Used for reading and updating profiles.
[Table("profiles")]
public class ProfileRecord : BaseModel
{
    [PrimaryKey("user_id", true)]
    public Guid UserId { get; set; }

    [Column("username")]
    public string Username { get; set; } = string.Empty;

    [Column("email")]
    public string Email { get; set; } = string.Empty;

    [Column("location")]
    public string? Location { get; set; }

    [Column("bio")]
    public string? Bio { get; set; }

    [Column("avatar_url")]
    public string? AvatarUrl { get; set; }

    [Column("favorite_categories")]
    public List<string>? FavoriteCategories { get; set; }

    [Column("role")]
    public string Role { get; set; } = "buyer";

    [Column("approval_status")]
    public string? ApprovalStatus { get; set; } = "APPROVED";

    [Column("is_suspended")]
    public bool IsSuspended { get; set; } = false;

    [Column("created_at")]
    public DateTime? CreatedAt { get; set; }
}

// Used only to create a missing profile row. It leaves out the columns
// that have database defaults (created_at, favorite_categories).
[Table("profiles")]
public class ProfileInsertRecord : BaseModel
{
    [PrimaryKey("user_id", true)]
    public Guid UserId { get; set; }

    [Column("username")]
    public string Username { get; set; } = string.Empty;

    [Column("email")]
    public string Email { get; set; } = string.Empty;

    [Column("role")]
    public string Role { get; set; } = "buyer";
}

[Table("items")]
public class ItemStatRecord : BaseModel
{
    [PrimaryKey("id")]
    public Guid Id { get; set; }

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("status")]
    public string? Status { get; set; }

    [Column("estimated_market_price")]
    public decimal? EstimatedMarketPrice { get; set; }

    [Column("created_at")]
    public DateTime? CreatedAt { get; set; }

    [Column("image_url")]
    public string? ImageUrl { get; set; }
}

[Table("price_history")]
public class PriceHistoryRecord : BaseModel
{
    [PrimaryKey("id")]
    public long Id { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("price")]
    public decimal Price { get; set; }

    [Column("recorded_at")]
    public DateTime? RecordedAt { get; set; }
}

[Table("trades")]
public class TradeActivityRecord : BaseModel
{
    [PrimaryKey("id")]
    public Guid Id { get; set; }

    [Column("proposer_id")]
    public Guid ProposerId { get; set; }

    [Column("receiver_id")]
    public Guid ReceiverId { get; set; }

    [Column("status")]
    public string? Status { get; set; }

    [Column("created_at")]
    public DateTime? CreatedAt { get; set; }
}

[Table("trade_items")]
public class TradeItemActivityRecord : BaseModel
{
    [PrimaryKey("id")]
    public Guid Id { get; set; }

    [Column("trade_id")]
    public Guid TradeId { get; set; }

    [Column("item_id")]
    public Guid ItemId { get; set; }

    [Column("offered_by_user_id")]
    public Guid OfferedByUserId { get; set; }
}

[Table("public_profiles")]
public class PublicNameRecord : BaseModel
{
    [PrimaryKey("user_id")]
    public Guid UserId { get; set; }

    [Column("username")]
    public string Username { get; set; } = string.Empty;
}

// ---------- The service ----------

public class ProfileService
{
    private const string AvatarBucket = "item-images";

    private readonly Supabase.Client _supabase;
    private string _cachedRole = "buyer";

    /// Raised after the profile name, photo, or role changes, so the sidebar can refresh.
    public event Action? ProfileChanged;

    public ProfileService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public bool IsSignedIn => _supabase.Auth.CurrentUser?.Id is not null;

    public string CurrentRole => IsSignedIn ? _cachedRole : "buyer";
    public bool IsBuyer => string.Equals(CurrentRole, "buyer", StringComparison.OrdinalIgnoreCase);
    public bool IsSeller => string.Equals(CurrentRole, "seller", StringComparison.OrdinalIgnoreCase);
    public bool IsAdmin => string.Equals(CurrentRole, "admin", StringComparison.OrdinalIgnoreCase);
    public bool CanListItems => IsSeller || IsAdmin;

    // ---------- Profile ----------

    /// Loads the signed-in user's profile. Creates the row if it's missing,
    /// which is what causes the items_user_id_fkey error when it doesn't exist.
    public async Task<ProfileData?> GetMyProfileAsync()
    {
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
        {
            _cachedRole = "buyer";
            return null;
        }

        var userId = Guid.Parse(user.Id);

        var record = await FindAsync(userId) ?? await CreateMissingAsync(userId, user.Email);
        if (record is null)
            return null;

        // If suspended by admin, sign them out immediately and block access
        if (record.IsSuspended)
        {
            try
            {
                await _supabase.Auth.SignOut();
            }
            catch { }

            _cachedRole = "buyer";
            return null;
        }

        _cachedRole = NormalizeRole(record.Role);

        return new ProfileData
        {
            UserId = record.UserId,
            Username = record.Username,
            Email = string.IsNullOrWhiteSpace(record.Email) ? (user.Email ?? string.Empty) : record.Email,
            Location = record.Location ?? string.Empty,
            Bio = record.Bio ?? string.Empty,
            AvatarUrl = record.AvatarUrl ?? string.Empty,
            FavoriteCategories = record.FavoriteCategories ?? new List<string>(),
            Role = _cachedRole,
            MemberSince = record.CreatedAt,
            ApprovalStatus = record.ApprovalStatus ?? "APPROVED",
            IsSuspended = record.IsSuspended
        };
    }

    public async Task<(bool Success, string? Error)> UpdateMyProfileAsync(
        string username, string location, string bio, IEnumerable<string> favoriteCategories)
    {
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
            return (false, "You're not signed in.");

        var userId = Guid.Parse(user.Id);

        try
        {
            var response = await _supabase
                .From<ProfileRecord>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId.ToString())
                .Set(x => x.Username, username.Trim())
                .Set(x => x.Location, location.Trim())
                .Set(x => x.Bio, bio.Trim())
                .Set(x => x.FavoriteCategories, favoriteCategories.ToList())
                .Update();

            if (response.Models.Count == 0)
                return (false, "Your profile row wasn't found, or you don't have permission to change it.");

            RaiseProfileChanged();
            return (true, null);
        }
        catch (Exception ex) when (ex.Message.Contains("23505") ||
                                   ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "That username is already taken.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    // ---------- Role & Permissions ----------

    public async Task<(bool Success, string Role, string? Error)> BecomeSellerAsync()
    {
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
            return (false, "buyer", "You're not signed in.");

        var userId = Guid.Parse(user.Id);

        try
        {
            var response = await _supabase
                .From<ProfileRecord>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId.ToString())
                .Set(x => x.ApprovalStatus, "PENDING")
                .Update();

            if (response.Models.Count == 0)
                return (false, CurrentRole, "Could not submit seller request.");

            RaiseProfileChanged();
            return (true, CurrentRole, null);
        }
        catch (Exception ex)
        {
            return (false, CurrentRole, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> AdminSetUserRoleAsync(Guid targetUserId, string role)
    {
        if (!IsSignedIn)
            return (false, "You're not signed in.");

        try
        {
            await _supabase.Rpc("admin_set_user_role", new Dictionary<string, object>
            {
                ["p_user"] = targetUserId,
                ["p_role"] = NormalizeRole(role)
            });
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    // ---------- Profile photo ----------

    /// Uploads a new profile photo, saves its URL on the profile, and deletes the old photo.
    public async Task<(bool Success, string? Url, string? Error)> UploadAvatarAsync(byte[] bytes, string extension)
    {
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
            return (false, null, "You're not signed in.");

        var userId = Guid.Parse(user.Id);
        var ext = string.IsNullOrWhiteSpace(extension) ? ".png" : extension.ToLowerInvariant();
        var path = $"avatars/{userId}/{Guid.NewGuid():N}{ext}";

        try
        {
            var oldUrl = (await FindAsync(userId))?.AvatarUrl;

            // A new file name every time, so we never need permission to overwrite.
            await _supabase.Storage
                .From(AvatarBucket)
                .Upload(bytes, path, new Supabase.Storage.FileOptions
                {
                    ContentType = ContentTypeFor(ext),
                    Upsert = false
                });

            var url = _supabase.Storage.From(AvatarBucket).GetPublicUrl(path);

            var saved = await SetAvatarUrlAsync(userId, url);
            if (!saved)
            {
                // Don't leave an unused file behind.
                await DeleteStoredAvatarAsync(url);
                return (false, null, "Your photo uploaded, but your profile couldn't be updated.");
            }

            await DeleteStoredAvatarAsync(oldUrl);
            RaiseProfileChanged();
            return (true, url, null);
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    public async Task<(bool Success, string? Error)> RemoveAvatarAsync()
    {
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
            return (false, "You're not signed in.");

        var userId = Guid.Parse(user.Id);

        try
        {
            var oldUrl = (await FindAsync(userId))?.AvatarUrl;

            // An empty string means "no photo".
            var saved = await SetAvatarUrlAsync(userId, string.Empty);
            if (!saved)
                return (false, "Your profile couldn't be updated.");

            await DeleteStoredAvatarAsync(oldUrl);
            RaiseProfileChanged();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    // ---------- Stats ----------

    public async Task<ProfileStats> GetMyStatsAsync()
    {
        var stats = new ProfileStats();
        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null)
            return stats;

        var response = await _supabase
            .From<ItemStatRecord>()
            .Select("id,title,status,estimated_market_price,created_at")
            .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, user.Id)
            .Get();

        var rows = response.Models;

        stats.ItemCount = rows.Count;
        stats.ListedCount = rows.Count(r => r.Status == "AVAILABLE");
        stats.TotalValue = rows.Sum(r => r.EstimatedMarketPrice ?? 0m);
        stats.Recent = rows
            .OrderByDescending(r => r.CreatedAt)
            .Take(4)
            .Select(r => new RecentItem(r.Title, r.CreatedAt))
            .ToList();

        return stats;
    }

    // ---------- Activity feed ----------

    /// Builds the activity feed from items you added, price changes, and trades.
    /// Each part is loaded on its own, so if one fails the others still show.
    public async Task<List<ActivityEntry>> GetMyActivityAsync()
    {
        var entries = new List<ActivityEntry>();

        var user = _supabase.Auth.CurrentUser;
        if (user?.Id is null || !Guid.TryParse(user.Id, out var userId))
            return entries;

        // ----- Items you added -----
        var myItems = new List<ItemStatRecord>();
        try
        {
            var itemsResponse = await _supabase
                .From<ItemStatRecord>()
                .Select("id,title,status,estimated_market_price,created_at,image_url")
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, user.Id)
                .Get();

            myItems = itemsResponse.Models;
        }
        catch
        {
            // Keep going with the other parts.
        }

        foreach (var item in myItems.Where(i => i.CreatedAt.HasValue))
        {
            entries.Add(new ActivityEntry
            {
                Kind = ActivityKind.ItemAdded,
                When = AsUtc(item.CreatedAt!.Value),
                ItemTitle = item.Title,
                ImageUrl = item.ImageUrl,
                NewPrice = item.EstimatedMarketPrice
            });
        }

        var itemLookup = new Dictionary<Guid, ItemStatRecord>();
        foreach (var item in myItems)
            itemLookup[item.Id] = item;


        // ----- Trades -----
        try
        {
            var asProposer = await _supabase
                .From<TradeActivityRecord>()
                .Select("id,proposer_id,receiver_id,status,created_at")
                .Filter("proposer_id", Supabase.Postgrest.Constants.Operator.Equals, user.Id)
                .Get();

            var asReceiver = await _supabase
                .From<TradeActivityRecord>()
                .Select("id,proposer_id,receiver_id,status,created_at")
                .Filter("receiver_id", Supabase.Postgrest.Constants.Operator.Equals, user.Id)
                .Get();

            var trades = asProposer.Models
                .Concat(asReceiver.Models)
                .GroupBy(t => t.Id)
                .Select(g => g.First())
                .Where(t => t.CreatedAt.HasValue)
                .OrderByDescending(t => t.CreatedAt)
                .Take(40)
                .ToList();

            if (trades.Count > 0)
            {
                var tradeIds = trades.Select(t => (object)t.Id.ToString()).ToList();

                var tradeItemsResponse = await _supabase
                    .From<TradeItemActivityRecord>()
                    .Select("id,trade_id,item_id,offered_by_user_id")
                    .Filter("trade_id", Supabase.Postgrest.Constants.Operator.In, tradeIds)
                    .Get();

                var tradeItems = tradeItemsResponse.Models;

                // Titles and pictures of items that aren't yours
                var missingIds = tradeItems
                    .Select(x => x.ItemId)
                    .Distinct()
                    .Where(id => !itemLookup.ContainsKey(id))
                    .Select(id => (object)id.ToString())
                    .ToList();

                if (missingIds.Count > 0)
                {
                    try
                    {
                        var missingResponse = await _supabase
                            .From<ItemStatRecord>()
                            .Select("id,title,image_url")
                            .Filter("id", Supabase.Postgrest.Constants.Operator.In, missingIds)
                            .Get();

                        foreach (var item in missingResponse.Models)
                            itemLookup[item.Id] = item;
                    }
                    catch
                    {
                        // Those items will show as "an item".
                    }
                }

                // Usernames of the people you traded with
                var names = new Dictionary<Guid, string>();
                var otherIds = trades
                    .Select(t => t.ProposerId == userId ? t.ReceiverId : t.ProposerId)
                    .Distinct()
                    .Select(id => (object)id.ToString())
                    .ToList();

                try
                {
                    var namesResponse = await _supabase
                        .From<PublicNameRecord>()
                        .Select("user_id,username")
                        .Filter("user_id", Supabase.Postgrest.Constants.Operator.In, otherIds)
                        .Get();

                    foreach (var person in namesResponse.Models)
                        names[person.UserId] = person.Username;
                }
                catch
                {
                    // They will show as "a collector".
                }

                string TitleOf(TradeItemActivityRecord row) =>
                    itemLookup.TryGetValue(row.ItemId, out var found) && !string.IsNullOrWhiteSpace(found.Title)
                        ? found.Title
                        : "an item";

                foreach (var trade in trades)
                {
                    var incoming = trade.ReceiverId == userId;
                    var otherId = incoming ? trade.ProposerId : trade.ReceiverId;

                    var rows = tradeItems.Where(x => x.TradeId == trade.Id).ToList();
                    var targetRows = rows.Where(x => x.OfferedByUserId == trade.ReceiverId).ToList();
                    var offeredRows = rows.Where(x => x.OfferedByUserId == trade.ProposerId).ToList();

                    var targetTitles = targetRows.Select(TitleOf).ToList();

                    var image = targetRows
                        .Select(r => itemLookup.TryGetValue(r.ItemId, out var found) ? found.ImageUrl : null)
                        .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));

                    entries.Add(new ActivityEntry
                    {
                        Kind = ActivityKind.Trade,
                        When = AsUtc(trade.CreatedAt!.Value),
                        ItemTitle = targetTitles.Count > 0 ? string.Join(", ", targetTitles) : "an item",
                        ImageUrl = image,
                        Counterparty = names.TryGetValue(otherId, out var otherName) ? otherName : string.Empty,
                        IsIncoming = incoming,
                        IsCash = offeredRows.Count == 0,
                        OfferedTitles = string.Join(", ", offeredRows.Select(TitleOf)),
                        TradeStatus = string.IsNullOrWhiteSpace(trade.Status) ? "PENDING" : trade.Status!
                    });
                }
            }
        }
        catch
        {
            // Trades are optional; the rest of the feed still shows.
        }

        return entries
            .OrderByDescending(e => e.When)
            .Take(150)
            .ToList();
    }

    // ---------- helpers ----------

    // Database dates without a time zone are treated as UTC.
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();

    private static string NormalizeRole(string? role) =>
        role?.Trim().ToLowerInvariant() switch
        {
            "admin" => "admin",
            "seller" => "seller",
            _ => "buyer"
        };

    private async Task<ProfileRecord?> FindAsync(Guid userId)
    {
        var response = await _supabase
            .From<ProfileRecord>()
            .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId.ToString())
            .Get();

        return response.Models.FirstOrDefault();
    }

    private async Task<bool> SetAvatarUrlAsync(Guid userId, string url)
    {
        var response = await _supabase
            .From<ProfileRecord>()
            .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId.ToString())
            .Set(x => x.AvatarUrl, url)
            .Update();

        return response.Models.Count > 0;
    }

    // Best effort: if a file can't be deleted, nothing breaks.
    private async Task DeleteStoredAvatarAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        try
        {
            var marker = $"/{AvatarBucket}/";
            var index = url.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0)
                return;

            var path = url[(index + marker.Length)..];
            var query = path.IndexOf('?');
            if (query >= 0)
                path = path[..query];

            await _supabase.Storage.From(AvatarBucket).Remove(new List<string> { path });
        }
        catch
        {
            // Ignore, leftover files are harmless.
        }
    }

    private async Task<ProfileRecord?> CreateMissingAsync(Guid userId, string? email)
    {
        try
        {
            await _supabase.Rpc("ensure_my_profile", new Dictionary<string, object>());
            var existing = await FindAsync(userId);
            if (existing is not null)
                return existing;
        }
        catch
        {
            // Fall through if RPC isn't available yet.
        }

        var baseName = string.IsNullOrWhiteSpace(email) ? "collector" : email.Split('@')[0];
        if (baseName.Length > 43)
            baseName = baseName[..43];

        // Try the plain name first; if the (unique) username is taken, add a short suffix.
        foreach (var name in new[] { baseName, $"{baseName}_{userId.ToString("N")[..6]}" })
        {
            try
            {
                await _supabase.From<ProfileInsertRecord>().Insert(new ProfileInsertRecord
                {
                    UserId = userId,
                    Username = name,
                    Email = email ?? string.Empty,
                    Role = "buyer"
                });

                break;
            }
            catch
            {
                // Try the next name, or fall through to the lookup below.
            }
        }

        return await FindAsync(userId);
    }

    // A listener that throws shouldn't make a successful save look like a failure.
    private void RaiseProfileChanged()
    {
        try
        {
            ProfileChanged?.Invoke();
        }
        catch
        {
            // Ignore listener errors.
        }
    }

    private static string ContentTypeFor(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        _ => "image/png"
    };
}