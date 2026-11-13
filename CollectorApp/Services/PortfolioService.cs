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

    public async Task<(CollectorItem? Item, string? Error)> AddItemAsync(CollectorItem newItem)
    {
        try
        {
            if (string.IsNullOrEmpty(newItem.Id))
            {
                newItem.Id = Guid.NewGuid().ToString();
            }
            
            newItem.CreatedAt = DateTime.UtcNow;

            var response = await _supabase.From<CollectorItem>().Insert(newItem);
            return (response.Models.FirstOrDefault(), null);
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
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
}