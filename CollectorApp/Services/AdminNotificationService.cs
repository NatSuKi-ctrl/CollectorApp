using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

namespace CollectorApp.Services;

public sealed class AdminNotificationService : IDisposable
{
    [Table("profiles")]
    private sealed class PendingApprovalRow : BaseModel
    {
        [PrimaryKey("user_id", false)]
        [Column("user_id")]
        public Guid UserId { get; set; }

        [Column("approval_status")]
        public string? ApprovalStatus { get; set; }
    }

    [Table("reported_items")]
    private sealed class PendingReportRow : BaseModel
    {
        [PrimaryKey("id", false)]
        [Column("id")]
        public Guid Id { get; set; }

        [Column("status")]
        public string Status { get; set; } = "PENDING";
    }

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly Supabase.Client _supabase;
    private Timer? _timer;
    private int _refreshing;
    private bool _firstLoadDone;

    public AdminNotificationService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public int PendingApprovals { get; private set; }
    public int ReportedItemsCount { get; private set; }
    
    public int TotalAdminAlerts => PendingApprovals + ReportedItemsCount;

    public event Action? Changed;
    public event Action<int>? NewSellerRequests;
    public event Action<int>? NewReportedItems;

    public void Start()
    {
        if (_timer != null) return;
        _timer = new Timer(_ => _ = RefreshAsync(), null, TimeSpan.Zero, PollInterval);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _firstLoadDone = false;
        PendingApprovals = 0;
        ReportedItemsCount = 0;
        Changed?.Invoke();
    }

    public async Task RefreshAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;

        try
        {
            if (_supabase.Auth.CurrentUser == null) return;

            var approvalsTask = _supabase
                .From<PendingApprovalRow>()
                .Select("user_id, approval_status")
                .Where(x => x.ApprovalStatus == "PENDING")
                .Get();

            var reportsTask = _supabase
                .From<PendingReportRow>()
                .Select("id, status")
                .Where(x => x.Status == "PENDING")
                .Get();

            await Task.WhenAll(approvalsTask, reportsTask);

            var approvalCount = approvalsTask.Result.Models.Count;
            var reportCount = reportsTask.Result.Models.Count;

            var prevApprovals = PendingApprovals;
            var prevReports = ReportedItemsCount;
            var isFirstLoad = !_firstLoadDone;
            _firstLoadDone = true;

            PendingApprovals = approvalCount;
            ReportedItemsCount = reportCount;

            if (approvalCount != prevApprovals || reportCount != prevReports)
            {
                Changed?.Invoke();
            }

            if (approvalCount > 0 && (isFirstLoad || approvalCount > prevApprovals))
                NewSellerRequests?.Invoke(approvalCount);

            if (reportCount > 0 && (isFirstLoad || reportCount > prevReports))
                NewReportedItems?.Invoke(reportCount);
        }
        catch
        {
        }
        finally
        {
            Interlocked.Exchange(ref _refreshing, 0);
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _timer = null;
    }
}