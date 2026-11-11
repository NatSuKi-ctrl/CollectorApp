using System.Net.Http.Json;
using CollectorApp.Services;

public class PriceTrackerService : IPriceTrackerService
{
    private readonly HttpClient _httpClient;
    // Your exact API key from the dashboard:
    private readonly string _apiKey = "955eb802dffb3c1417cf468313ab0846";

    public PriceTrackerService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<ProductPriceModel> GetLatestPriceAsync(string targetUrl)
    {
        // ScraperAPI endpoint formatting
        string requestUri = $"https://api.scraperapi.com?api_key={_apiKey}&url={Uri.EscapeDataString(targetUrl)}";
        
        try
        {
            // If using Structured Data / JSON endpoint, it will map directly to your model
            var response = await _httpClient.GetFromJsonAsync<ProductPriceModel>(requestUri);
            return response ?? new ProductPriceModel { Title = "No data returned" };
        }
        catch (Exception ex)
        {
            return new ProductPriceModel { Title = $"Error: {ex.Message}" };
        }
    }
}