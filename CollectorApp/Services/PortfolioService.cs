using CollectorApp.Models;
using Supabase;

namespace CollectorApp.Services;

public class PortfolioService
{
    private const long MaxImageBytes = 5 * 1024 * 1024;

    private readonly Supabase.Client _supabase;
    private readonly ProfileService _profileService;

    public PortfolioService(Supabase.Client supabase, ProfileService profileService)
    {
        _supabase = supabase;
        _profileService = profileService;
    }

    public async Task<List<ItemModel>> GetUserItemsAsync(Guid userId)
    {
        var response = await _supabase
            .From<ItemModel>()
            .Where(x => x.UserId == userId)
            .Order("created_at", Supabase.Postgrest.Constants.Ordering.Descending)
            .Get();

        return response.Models;
    }

    public async Task<List<ItemModel>> GetAllItemsForAdminAsync()
    {
        if (!_profileService.IsAdmin)
            return new List<ItemModel>();

        var response = await _supabase
            .From<ItemModel>()
            .Order(x => x.CreatedAt!, Supabase.Postgrest.Constants.Ordering.Descending)
            .Get();

        return response.Models;
    }

    public async Task<ItemModel?> AddItemAsync(ItemModel newItem)
    {
        var currentUserId = GetCurrentUserId();
        if (!currentUserId.HasValue)
            throw new UnauthorizedAccessException("You must be signed in to add items.");

        if (newItem.UserId == Guid.Empty)
            newItem.UserId = currentUserId.Value;

        if (newItem.Id == Guid.Empty)
            newItem.Id = Guid.NewGuid();

        if (string.IsNullOrWhiteSpace(newItem.Status))
            newItem.Status = "DRAFT";

        if (string.Equals(newItem.Status, "AVAILABLE", StringComparison.OrdinalIgnoreCase) && !_profileService.CanListItems)
            throw new UnauthorizedAccessException("Only seller or admin accounts can list items on the Marketplace.");

        if (string.IsNullOrWhiteSpace(newItem.Category))
            newItem.Category = "Other";

        var response = await _supabase.From<ItemModel>().Insert(newItem);
        return response.Models.FirstOrDefault();
    }

    // NOTE: estimated_market_price / last_price_sync are intentionally NOT written here.
    // They belong to the sync-item-price edge function; writing a stale local copy would
    // overwrite fresh prices and would let a seller forge their own "market value".
    public async Task<ItemModel?> UpdateItemAsync(ItemModel updatedItem)
    {
        if (string.Equals(updatedItem.Status, "AVAILABLE", StringComparison.OrdinalIgnoreCase) && !_profileService.CanListItems)
            throw new UnauthorizedAccessException("Only seller or admin accounts can list items on the Marketplace.");

        try
        {
            var response = await _supabase
                .From<ItemModel>()
                .Where(x => x.Id == updatedItem.Id)
                .Set(x => x.Title, updatedItem.Title)
                .Set(x => x.Description, updatedItem.Description)
                .Set(x => x.Condition, updatedItem.Condition)
                .Set(x => x.Category, updatedItem.Category)
                .Set(x => x.ImageUrl, updatedItem.ImageUrl)
                .Set(x => x.ImageUrls, updatedItem.ImageUrls)
                .Set(x => x.PurchasePrice, updatedItem.PurchasePrice)
                .Set(x => x.AskingPrice, updatedItem.AskingPrice)
                .Set(x => x.EbaySearchQuery, updatedItem.EbaySearchQuery)
                .Set(x => x.Status, updatedItem.Status)
                .Update();

            return response.Models.FirstOrDefault();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error updating item: {ex.Message}");
            throw;
        }
    }

    public async Task<bool> DeleteItemAsync(Guid itemId)
    {
        try
        {
            await _supabase.From<ItemModel>().Where(x => x.Id == itemId).Delete();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error deleting item: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Backwards-compatible wrapper. Returns null on failure (error is only logged).
    /// Prefer <see cref="UploadImageWithErrorAsync"/> so the UI can show why it failed.
    /// </summary>
    public async Task<string?> UploadImageAsync(byte[] imageBytes, string fileName)
    {
        var (url, _) = await UploadImageWithErrorAsync(imageBytes, fileName);
        return url;
    }

    /// <summary>
    /// Uploads an image to the "item-images" bucket and returns (publicUrl, null) on success
    /// or (null, humanReadableError) on failure.
    /// </summary>
    public async Task<(string? Url, string? Error)> UploadImageWithErrorAsync(byte[] imageBytes, string fileName)
    {
        var currentUserId = GetCurrentUserId();
        if (!currentUserId.HasValue)
            return (null, "You must be signed in to upload images.");

        try
        {
            var cleanName = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(cleanName))
                cleanName = $"{Guid.NewGuid():N}.jpg";

            var storagePath = fileName.StartsWith($"items/{currentUserId.Value}/", StringComparison.OrdinalIgnoreCase)
                ? fileName
                : $"items/{currentUserId.Value}/{cleanName}";

            var extension = Path.GetExtension(storagePath);
            var contentType = ImageContentTypeFor(extension);

            if (contentType is null)
                return (null, $"Unsupported file type '{extension}'. Use JPG, PNG, WEBP, GIF or AVIF.");

            if (imageBytes is null || imageBytes.Length == 0)
                return (null, "The image is empty.");

            if (imageBytes.Length > MaxImageBytes)
                return (null, $"The image is {imageBytes.Length / 1024d / 1024d:F1} MB. The maximum is {MaxImageBytes / 1024 / 1024} MB.");

            var bucket = _supabase.Storage.From("item-images");

            await bucket.Upload(imageBytes, storagePath, new Supabase.Storage.FileOptions
            {
                ContentType = contentType,
                Upsert = false
            });

            return (bucket.GetPublicUrl(storagePath), null);
        }
        catch (Exception ex)
        {
            // Typical causes: storage RLS policy, bucket missing/not public, bucket MIME/size limit.
            System.Diagnostics.Debug.WriteLine($"Error uploading image: {ex}");
            return (null, ex.Message);
        }
    }

    public async Task<(bool Success, string Message)> SyncItemPriceAsync(Guid itemId, string searchQuery)
    {
        try
        {
            var payload = new Dictionary<string, object>
            {
                { "item_id", itemId.ToString() },
                { "ebay_search_query", searchQuery }
            };

            var jsonPayload = System.Text.Json.JsonSerializer.Serialize(payload);
            var content = new StringContent(jsonPayload, System.Text.Encoding.UTF8, "application/json");

            var accessToken = _supabase.Auth.CurrentSession?.AccessToken;

            using var httpClient = new HttpClient();

            httpClient.DefaultRequestHeaders.Add("apikey", "sb_publishable_Z87cbeULQI61x-epLrdBIA_Z26sLGxp");
            httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var functionUrl = "https://wvpeugmyentdcemmubpp.supabase.co/functions/v1/sync-item-price";
            var httpResponse = await httpClient.PostAsync(functionUrl, content);
            var responseString = await httpResponse.Content.ReadAsStringAsync();

            if (!httpResponse.IsSuccessStatusCode || responseString.Contains("\"error\""))
            {
                return (false, responseString);
            }

            return (true, "Market price synced!");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Edge Function error: {ex.Message}");
            return (false, ex.Message);
        }
    }

    private static string? ImageContentTypeFor(string? extension) =>
        extension?.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".avif" => "image/avif",
            _ => null
        };

    private Guid? GetCurrentUserId()
    {
        var idStr = _supabase.Auth.CurrentUser?.Id;
        return Guid.TryParse(idStr, out var guid) ? guid : null;
    }
}