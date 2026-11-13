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

    public async Task<List<CollectorItem>> GetUserItemsAsync(string userId)
    {
        var response = await _supabase
            .From<CollectorItem>()
            .Where(x => x.UserId == userId)
            // HERE IS THE FIX: We use the full namespace so Rider can find it
            .Order(x => x.CreatedAt, Supabase.Postgrest.Constants.Ordering.Descending) 
            .Get();

        return response.Models;
    }

    public async Task<CollectorItem?> AddItemAsync(CollectorItem newItem)
    {
        try
        {
            newItem.CreatedAt = DateTime.UtcNow;
            
            // Fallback if the ID is somehow empty
            if (string.IsNullOrEmpty(newItem.Id))
            {
                newItem.Id = Guid.NewGuid().ToString();
            }

            var response = await _supabase.From<CollectorItem>().Insert(newItem);
            return response.Models.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error inserting item: {ex.Message}");
            return null;
        }
    }

    public async Task<bool> DeleteItemAsync(string itemId)
    {
        try
        {
            await _supabase.From<CollectorItem>().Where(x => x.Id == itemId).Delete();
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
            var publicUrl = bucket.GetPublicUrl(fileName);
            
            return publicUrl;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error uploading image: {ex.Message}");
            return null;
        }
    }
}