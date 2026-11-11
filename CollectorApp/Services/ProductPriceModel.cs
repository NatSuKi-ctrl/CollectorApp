public class ProductPriceModel
{
    public string ProductId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public decimal CurrentPrice { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime LastChecked { get; set; }
}

public interface IPriceTrackerService
{
    Task<ProductPriceModel> GetLatestPriceAsync(string productUrlOrId);
}