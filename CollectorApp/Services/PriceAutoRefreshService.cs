using CollectorApp.Models;
using Supabase;

namespace CollectorApp.Services;

public sealed class PriceAutoRefreshService : IDisposable
{
    private readonly Supabase.Client _supabase;
    private readonly PortfolioService _portfolioService;
    private readonly CurrencyService _currencyService;

    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    public bool IsAutoSyncEnabled { get; set; } = true;
    public TimeSpan Interval { get; } = TimeSpan.FromMinutes(5);
    public DateTimeOffset? LastAutoRefreshAt { get; private set; }

    public event Action? AutoRefreshCompleted;

    public PriceAutoRefreshService(
        Supabase.Client supabase,
        PortfolioService portfolioService,
        CurrencyService currencyService)
    {
        _supabase = supabase;
        _portfolioService = portfolioService;
        _currencyService = currencyService;
    }

    public void Start()
    {
        if (_loopTask != null && !_loopTask.IsCompleted)
            return;

        _cts = new CancellationTokenSource();
        _timer = new PeriodicTimer(Interval);
        _loopTask = RunLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }

        _timer?.Dispose();
        _timer = null;
        _cts?.Dispose();
        _cts = null;
        _loopTask = null;
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        await _currencyService.RefreshExchangeRateAsync();

        try
        {
            while (_timer != null && await _timer.WaitForNextTickAsync(ct))
            {
                if (!IsAutoSyncEnabled)
                    continue;

                await RefreshNowAsync(syncMarketPrices: true, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    public async Task RefreshNowAsync(bool syncMarketPrices = true, CancellationToken ct = default)
    {
        if (!await _syncLock.WaitAsync(0, ct))
            return;

        try
        {
            await _currencyService.RefreshExchangeRateAsync();

            try
            {
                await _supabase.Rpc("cleanup_expired_declined_trades", new Dictionary<string, object>());
            }
            catch
            {
                // Ignore if RPC isn't deployed yet
            }

            var user = _supabase.Auth.CurrentUser;
            if (syncMarketPrices && user != null && Guid.TryParse(user.Id, out var userId))
            {
                var items = await _portfolioService.GetUserItemsAsync(userId);
                foreach (var item in items.Take(10))
                {
                    if (ct.IsCancellationRequested)
                        break;

                    var query = string.IsNullOrWhiteSpace(item.EbaySearchQuery)
                        ? item.Title
                        : item.EbaySearchQuery;

                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        await _portfolioService.SyncItemPriceAsync(item.Id, query);
                    }
                }
            }

            LastAutoRefreshAt = DateTimeOffset.UtcNow;
            AutoRefreshCompleted?.Invoke();
        }
        catch
        {
            // Resilient against transient network errors
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public void Dispose()
    {
        Stop();
        _syncLock.Dispose();
    }
}