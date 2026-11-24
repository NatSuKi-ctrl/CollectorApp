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
}

public record RecentItem(string Title, DateTime? AddedAt);

public class ProfileStats
{
    public int ItemCount { get; set; }
    public int ListedCount { get; set; }
    public decimal TotalValue { get; set; }
    public List<RecentItem> Recent { get; set; } = new();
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
            MemberSince = record.CreatedAt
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
        if (!IsSignedIn)
            return (false, "buyer", "You're not signed in.");

        try
        {
            var res = await _supabase.Rpc("become_seller", new Dictionary<string, object>());
            var rawRole = res?.Content?.Trim().Trim('"');
            _cachedRole = NormalizeRole(rawRole);
            RaiseProfileChanged();
            return (true, _cachedRole, null);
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

    // ---------- helpers ----------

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