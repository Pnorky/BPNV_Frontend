using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class OilServiceHistoryViewModel(StoreApiClient api) : ObservableObject
{
    private (string? Search, DateOnly? From, DateOnly? To, ApiCustomerAccountChargeStatus? Status) _filter;
    private int _generation;

    [ObservableProperty] private string? _search;
    [ObservableProperty] private DateTimeOffset? _fromDate;
    [ObservableProperty] private DateTimeOffset? _toDate;
    [ObservableProperty] private string _selectedStatus = "All";
    [ObservableProperty] private IReadOnlyList<OilServiceJobSummaryResponse> _jobs = [];
    [ObservableProperty] private OilServiceJobSummaryResponse? _selectedJob;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _pageSize = 10;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string? _errorMessage;

    public IReadOnlyList<string> Statuses { get; } = ["All", "Completed", "Voided"];

    partial void OnPageSizeChanged(int value) => _ = LoadPageAsync(1);

    [RelayCommand]
    private Task LoadAsync()
    {
        if (FromDate?.Date > ToDate?.Date)
        {
            ErrorMessage = "The end date cannot be before the start date.";
            return Task.CompletedTask;
        }
        _filter = (Search?.Trim(), ToDateOnly(FromDate), ToDateOnly(ToDate), SelectedStatus switch
        {
            "Completed" => ApiCustomerAccountChargeStatus.Posted,
            "Voided" => ApiCustomerAccountChargeStatus.Voided,
            _ => null
        });
        return LoadPageAsync(1);
    }

    [RelayCommand]
    private Task PreviousAsync() => Page > 1 ? LoadPageAsync(Page - 1) : Task.CompletedTask;

    [RelayCommand]
    private Task NextAsync() => (long)Page * PageSize < TotalCount ? LoadPageAsync(Page + 1) : Task.CompletedTask;

    internal async Task<OilServiceJobDetailsResponse?> LoadSelectedAsync()
    {
        if (SelectedJob is not { } job || IsBusy) return null;
        IsBusy = true;
        try { return await api.GetOilServiceJobAsync(job.Id); }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ErrorMessage = UserFacingErrors.Get(exception, "The selected job could not be loaded.");
            return null;
        }
        finally { IsBusy = false; }
    }

    internal Task<OilServiceJobDetailsResponse> VoidAsync(Guid id, string reason) => api.VoidOilServiceJobAsync(id, reason);

    private async Task LoadPageAsync(int page)
    {
        var generation = ++_generation;
        IsBusy = true;
        ErrorMessage = null;
        SelectedJob = null;
        try
        {
            var (search, from, to, status) = _filter;
            var pageSize = PageSize;
            var result = await api.GetOilServiceJobsAsync(search, from, to, status, page, pageSize);
            if (generation != _generation) return;
            var lastPage = Math.Max(1, (int)Math.Ceiling(result.TotalCount / (double)pageSize));
            if (page > lastPage)
            {
                await LoadPageAsync(lastPage);
                return;
            }
            Jobs = result.Items;
            Page = result.Page;
            TotalCount = result.TotalCount;
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (generation == _generation) ErrorMessage = UserFacingErrors.Get(exception, "Oil Service history could not be loaded.");
        }
        finally
        {
            if (generation == _generation) IsBusy = false;
        }
    }

    private static DateOnly? ToDateOnly(DateTimeOffset? value) => value is { } date ? DateOnly.FromDateTime(date.Date) : null;
    internal static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
}
