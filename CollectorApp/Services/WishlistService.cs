using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Maui.Storage;

namespace CollectorApp.Services;

public class WishlistItem
{
    public string Name { get; set; } = string.Empty;
    public string Price { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Icon { get; set; } = "♡";

    // Details carried over from the marketplace listing (all optional,
    // so wishlist items saved before this change still load).
    public Guid? MarketplaceItemId { get; set; }
    public string? ImageUrl { get; set; }
    public string? Category { get; set; }
    public string? SellerName { get; set; }
    public string? SellerLocation { get; set; }

    // File name (not full path) of an image the user picked from their device.
    public string? LocalImageFile { get; set; }

    [JsonIgnore]
    public MudBlazor.Color StatusColor => Status switch
    {
        "Priority" => MudBlazor.Color.Success,
        "Interested" => MudBlazor.Color.Warning,
        _ => MudBlazor.Color.Info
    };
}

public class WishlistService
{
    private const string StorageKey = "collectorapp-wishlist-items";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> LegacySampleNames = new(StringComparer.Ordinal)
    {
        "Hotwheels Lamborghini Aventador J",
        "Sanrio PomPompurin",
        "Pokemon"
    };

    private static string ImageFolder => Path.Combine(FileSystem.AppDataDirectory, "wishlist-images");

    private readonly Dictionary<string, string> _imageCache = new();
    private List<WishlistItem> _items = new();

    public IReadOnlyList<WishlistItem> Items => _items;
    public bool LoadFailed { get; private set; }
    public event Action? Changed;

    public WishlistService()
    {
        Load();
    }

    public bool Contains(Guid marketplaceItemId) =>
        _items.Any(i => i.MarketplaceItemId == marketplaceItemId);

    public void Add(WishlistItem item)
    {
        _items.Insert(0, item);
        Save();
    }

    public bool Remove(WishlistItem item)
    {
        if (!_items.Remove(item))
            return false;

        DeleteLocalImage(item);
        Save();
        return true;
    }

    /// Hearts or un-hearts a marketplace listing. Returns true if it is now in the wishlist.
    public bool ToggleMarketplaceItem(ItemModel listing, string? sellerName, string? sellerLocation)
    {
        var existing = _items.FirstOrDefault(i => i.MarketplaceItemId == listing.Id);
        if (existing is not null)
        {
            Remove(existing);
            return false;
        }

        Add(new WishlistItem
        {
            MarketplaceItemId = listing.Id,
            Name = listing.Title,
            Price = listing.AskingPrice.HasValue ? $"${listing.AskingPrice.Value:N2}" : "Open to Offers",
            Description = string.IsNullOrWhiteSpace(listing.Description)
                ? "No condition notes provided."
                : listing.Description,
            Target = listing.EstimatedMarketPrice.HasValue
                ? $"Est. market: ${listing.EstimatedMarketPrice.Value:N2}"
                : "From Marketplace",
            Status = "Interested",
            ImageUrl = listing.ImageUrl,
            Category = listing.Category,
            SellerName = sellerName,
            SellerLocation = sellerLocation
        });
        return true;
    }

    // ---------- Local images ----------

    /// Saves picked image bytes into the app's storage and returns the file name to keep on the item.
    public string SaveImage(byte[] bytes, string extension)
    {
        Directory.CreateDirectory(ImageFolder);

        var ext = string.IsNullOrWhiteSpace(extension) ? ".png" : extension.ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{ext}";
        File.WriteAllBytes(Path.Combine(ImageFolder, fileName), bytes);
        return fileName;
    }

    /// Returns something an <img src> can show: the marketplace URL, or the local file as a data URI.
    public string? GetImageSrc(WishlistItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.ImageUrl))
            return item.ImageUrl;

        if (string.IsNullOrWhiteSpace(item.LocalImageFile))
            return null;

        if (_imageCache.TryGetValue(item.LocalImageFile, out var cached))
            return cached;

        var path = Path.Combine(ImageFolder, item.LocalImageFile);
        if (!File.Exists(path))
            return null;

        var dataUri = ToDataUri(File.ReadAllBytes(path), Path.GetExtension(path));
        _imageCache[item.LocalImageFile] = dataUri;
        return dataUri;
    }

    public static string ToDataUri(byte[] bytes, string? extension)
    {
        var mime = (extension ?? string.Empty).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/png"
        };
        return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
    }

    private void DeleteLocalImage(WishlistItem item)
    {
        if (string.IsNullOrWhiteSpace(item.LocalImageFile))
            return;

        _imageCache.Remove(item.LocalImageFile);
        try
        {
            File.Delete(Path.Combine(ImageFolder, item.LocalImageFile));
        }
        catch (IOException)
        {
            // Not critical if the file can't be deleted right now.
        }
    }

    // ---------- Saving / loading ----------

    private void Load()
    {
        var saved = Preferences.Default.Get(StorageKey, string.Empty);
        if (string.IsNullOrWhiteSpace(saved))
            return;

        try
        {
            var all = JsonSerializer.Deserialize<List<WishlistItem>>(saved, JsonOptions) ?? new();
            _items = all.Where(i => !LegacySampleNames.Contains(i.Name)).ToList();

            if (_items.Count != all.Count)
                Save();
        }
        catch (JsonException)
        {
            _items = new();
            LoadFailed = true;
        }
    }

    private void Save()
    {
        Preferences.Default.Set(StorageKey, JsonSerializer.Serialize(_items, JsonOptions));
        Changed?.Invoke();
    }
}