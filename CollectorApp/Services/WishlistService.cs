using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CollectorApp.Models;
using Microsoft.Maui.Storage;


namespace CollectorApp.Services;

public class WishlistItem
{
    public string Name { get; set; } = string.Empty;

    // Display text. Used as a fallback when there is no numeric price (e.g. "Open to Offers").
    public string Price { get; set; } = string.Empty;

    // Numeric price + the currency it was entered in ("USD" or "PHP"), so it can be converted.
    public decimal? PriceAmount { get; set; }
    public string PriceCurrency { get; set; } = "USD";

    // Marketplace estimated market value, always in USD.
    public decimal? EstimatedMarketUsd { get; set; }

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

    // File names of images the user picked from their device.
    public string? LocalImageFile { get; set; }
    public List<string> LocalImageFiles { get; set; } = new();

    [JsonIgnore]
    public MudBlazor.Color StatusColor => Status switch
    {
        "Priority" => MudBlazor.Color.Success,
        "Interested" => MudBlazor.Color.Warning,
        "Planning" => MudBlazor.Color.Primary,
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

        DeleteLocalImages(item);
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
            PriceAmount = listing.AskingPrice,
            PriceCurrency = "USD",
            EstimatedMarketUsd = listing.EstimatedMarketPrice,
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

    /// Returns all image URIs (marketplace URL or local files as data URIs) for a wishlist item.
    public List<string> GetAllImageSrcs(WishlistItem item)
    {
        var list = new List<string>();

        if (item.LocalImageFiles != null && item.LocalImageFiles.Any())
        {
            foreach (var file in item.LocalImageFiles)
            {
                var src = GetImageSrcFromPath(file);
                if (!string.IsNullOrWhiteSpace(src))
                    list.Add(src);
            }
        }
        else if (!string.IsNullOrWhiteSpace(item.LocalImageFile))
        {
            var src = GetImageSrcFromPath(item.LocalImageFile);
            if (!string.IsNullOrWhiteSpace(src))
                list.Add(src);
        }

        if (!list.Any() && !string.IsNullOrWhiteSpace(item.ImageUrl))
        {
            list.Add(item.ImageUrl);
        }

        return list;
    }

    private string? GetImageSrcFromPath(string fileName)
    {
        if (_imageCache.TryGetValue(fileName, out var cached))
            return cached;

        var path = Path.Combine(ImageFolder, fileName);
        if (!File.Exists(path))
            return null;

        var dataUri = ToDataUri(File.ReadAllBytes(path), Path.GetExtension(path));
        _imageCache[fileName] = dataUri;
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

    private void DeleteLocalImages(WishlistItem item)
    {
        var filesToDelete = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.LocalImageFile))
            filesToDelete.Add(item.LocalImageFile);
        if (item.LocalImageFiles != null)
            filesToDelete.AddRange(item.LocalImageFiles);

        foreach (var file in filesToDelete.Distinct())
        {
            _imageCache.Remove(file);
            try
            {
                File.Delete(Path.Combine(ImageFolder, file));
            }
            catch (IOException)
            {
                // Not critical if the file can't be deleted right now.
            }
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

            var migrated = false;
            foreach (var item in _items)
            {
                migrated |= MigrateLegacyPrice(item);
                // Ensure LocalImageFiles is populated if only LocalImageFile was present
                if (item.LocalImageFiles == null)
                {
                    item.LocalImageFiles = new();
                }
                if (!string.IsNullOrWhiteSpace(item.LocalImageFile) && !item.LocalImageFiles.Contains(item.LocalImageFile))
                {
                    item.LocalImageFiles.Add(item.LocalImageFile);
                    migrated = true;
                }
            }

            if (_items.Count != all.Count || migrated)
                Save();
        }
        catch (JsonException)
        {
            _items = new();
            LoadFailed = true;
        }
    }

    private static bool MigrateLegacyPrice(WishlistItem item)
    {
        var changed = false;

        if (!item.PriceAmount.HasValue && TryParseMoney(item.Price, out var priceValue, out var priceCurrency))
        {
            item.PriceAmount = priceValue;
            item.PriceCurrency = priceCurrency;
            changed = true;
        }

        const string marketPrefix = "Est. market:";
        if (!item.EstimatedMarketUsd.HasValue
            && item.Target.StartsWith(marketPrefix, StringComparison.Ordinal)
            && TryParseMoney(item.Target[marketPrefix.Length..], out var marketValue, out var marketCurrency)
            && marketCurrency == "USD")
        {
            item.EstimatedMarketUsd = marketValue;
            changed = true;
        }

        return changed;
    }

    private static bool TryParseMoney(string? text, out decimal amount, out string currency)
    {
        amount = 0;
        currency = "USD";

        var s = text?.Trim();
        if (string.IsNullOrEmpty(s))
            return false;

        if (s.StartsWith('₱'))
        {
            currency = "PHP";
            s = s[1..];
        }
        else if (s.StartsWith('$'))
        {
            s = s[1..];
        }
        else
        {
            return false;
        }

        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
    }

    private void Save()
    {
        Preferences.Default.Set(StorageKey, JsonSerializer.Serialize(_items, JsonOptions));
        Changed?.Invoke();
    }
}