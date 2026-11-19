using CollectorApp.Models;
using Supabase;

namespace CollectorApp.Services;

public class PortfolioService
{
    private readonly Supabase.Client _supabase;

    public PortfolioService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public async Task<List<ItemModel>> GetUserItemsAsync(Guid userId)
    {
        var response = await _supabase
            .From<ItemModel>()
            .Where(x => x.UserId == userId)
            .Order(x => x.CreatedAt!, Supabase.Postgrest.Constants.Ordering.Descending)
            .Get();

        return response.Models;
    }

    public async Task<ItemModel?> AddItemAsync(ItemModel newItem)
    {
        if (newItem.Id == Guid.Empty)
        {
            newItem.Id = Guid.NewGuid();
        }

        var response = await _supabase.From<ItemModel>().Insert(newItem);
        return response.Models.FirstOrDefault();
    }

    public async Task<ItemModel?> UpdateItemAsync(ItemModel updatedItem)
    {
        try
        {
            var response = await _supabase.From<ItemModel>().Update(updatedItem);
            return response.Models.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error updating item: {ex.Message}");
            return null;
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
            Console.WriteLine($"Error deleting item: {ex.Message}");
            return false;
        }
    }

    public async Task<string?> UploadImageAsync(byte[] imageBytes, string fileName)
    {
        try
        {
            var storage = _supabase.Storage;
            var bucket = storage.From("item-images");

            await bucket.Upload(imageBytes, fileName);
            return bucket.GetPublicUrl(fileName);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error uploading image: {ex.Message}");
            return null;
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
            Console.WriteLine($"Edge Function error: {ex.Message}");
            return (false, ex.Message);
        }
    }
}