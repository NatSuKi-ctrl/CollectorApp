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
}