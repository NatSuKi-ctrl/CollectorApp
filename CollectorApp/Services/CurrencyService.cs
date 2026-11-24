using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace CollectorApp.Services;

public class CurrencyService
{
    private readonly HttpClient _httpClient;
    private decimal _usdToPhpRate = 58.00m; // Fallback rate if offline
    private DateTimeOffset _lastRateFetch = DateTimeOffset.MinValue;

    public string SelectedCurrency { get; private set; } = "USD"; // "USD" or "PHP"
    public decimal UsdToPhpRate => _usdToPhpRate;
    public bool IsPhp => string.Equals(SelectedCurrency, "PHP", StringComparison.OrdinalIgnoreCase);

    public event Action? CurrencyChanged;

    public CurrencyService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
    }

    public async Task RefreshExchangeRateAsync(bool force = false)
    {
        if (!force && (DateTimeOffset.UtcNow - _lastRateFetch) < TimeSpan.FromHours(1))
            return;

        try
        {
            var resp = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(
                "https://open.er-api.com/v6/latest/USD");

            if (resp?.Rates != null && resp.Rates.TryGetValue("PHP", out var phpRate) && phpRate > 0)
            {
                _usdToPhpRate = phpRate;
                _lastRateFetch = DateTimeOffset.UtcNow;
                CurrencyChanged?.Invoke();
            }
        }
        catch
        {
            // Keep existing or fallback rate silently on mobile/network hiccups
        }
    }

    public void SetCurrency(string currencyCode)
    {
        var normalized = string.Equals(currencyCode, "PHP", StringComparison.OrdinalIgnoreCase)
            ? "PHP"
            : "USD";

        if (SelectedCurrency == normalized)
            return;

        SelectedCurrency = normalized;
        CurrencyChanged?.Invoke();
    }

    public void ToggleCurrency()
    {
        SetCurrency(IsPhp ? "USD" : "PHP");
    }

    public decimal ConvertFromUsd(decimal usdAmount)
    {
        return IsPhp
            ? Math.Round(usdAmount * _usdToPhpRate, 2)
            : Math.Round(usdAmount, 2);
    }

    public string FormatUsd(decimal? usdAmount, string fallbackText = "Pending")
    {
        if (!usdAmount.HasValue)
            return fallbackText;

        var converted = ConvertFromUsd(usdAmount.Value);
        return IsPhp
            ? $"₱{converted:N2}"
            : $"${converted:N2}";
    }

    public string FormatDeltaFromUsd(decimal? usdDelta, bool forceNegativeSign = false)
    {
        if (!usdDelta.HasValue)
            return IsPhp ? "₱0.00" : "$0.00";

        var converted = ConvertFromUsd(usdDelta.Value);
        var absVal = Math.Abs(converted);
        var prefix = forceNegativeSign
            ? "-"
            : (converted < 0 ? "-" : "");

        return IsPhp
            ? $"{prefix}₱{absVal:N2}"
            : $"{prefix}${absVal:N2}";
    }

    private sealed class ExchangeRateApiResponse
    {
        [JsonPropertyName("rates")]
        public Dictionary<string, decimal>? Rates { get; set; }
    }
}