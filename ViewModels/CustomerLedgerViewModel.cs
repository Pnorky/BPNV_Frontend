using Avalonia.Platform.Storage;
using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

internal partial class CustomerLedgerViewModel(StoreApiClient api, INotificationService notifications,
    CustomerRunningBalanceResponse account, DateOnly fromDate, DateOnly toDate) : ObservableObject
{
    private int _loadGeneration;
    private (DateOnly From, DateOnly To) _period = (fromDate, toDate);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApplyPeriod), nameof(CanExport))]
    private DateTimeOffset? _fromDate = StoreDateTime.AtStoreMidnight(fromDate.ToDateTime(TimeOnly.MinValue));
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApplyPeriod), nameof(CanExport))]
    private DateTimeOffset? _toDate = StoreDateTime.AtStoreMidnight(toDate.ToDateTime(TimeOnly.MinValue));
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TotalsDisplay))] private CustomerRunningBalanceResponse _summary = account;
    [ObservableProperty] private IReadOnlyList<CustomerLedgerEntryResponse> _entries = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasChargeLines))] private CustomerLedgerEntryResponse? _selectedEntry;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _pageSize = 10;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApplyPeriod), nameof(CanExport))] private bool _isBusy;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanExport))] private string? _errorMessage;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanExport))] private bool _hasLoadedPeriod;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanExport))] private bool _isExporting;

    public string Heading => $"{Summary.CustomerName} · {Summary.AccountNumber}";
    public string Period => $"Showing {_period.From:MMM d, yyyy} – {_period.To:MMM d, yyyy}";
    public bool CanApplyPeriod => !IsBusy && SelectedPeriod.HasValue;
    public bool CanExport => !IsBusy && !IsExporting && ErrorMessage is null && HasLoadedPeriod && SelectedPeriod == _period;
    public bool HasChargeLines => SelectedEntry?.Lines.Count > 0;
    public string TotalsDisplay => $"Previous balance: ₱{Summary.PreviousBalance:N2}   ·   Charges: ₱{Summary.Charges:N2}" +
        $"   ·   Payments: ₱{Summary.Payments:N2}   ·   Closing balance: ₱{Summary.ClosingBalance:N2}";

    private (DateOnly From, DateOnly To)? SelectedPeriod
    {
        get
        {
            if (FromDate is not { } start || ToDate is not { } end) return null;
            var from = DateOnly.FromDateTime(start.Date);
            var to = DateOnly.FromDateTime(end.Date);
            return from != DateOnly.MinValue && to != DateOnly.MaxValue && from <= to ? (from, to) : null;
        }
    }

    partial void OnPageSizeChanged(int value) => _ = LoadPageAsync(1);

    [RelayCommand]
    private Task ApplyPeriodAsync()
    {
        if (IsBusy || SelectedPeriod is not { } period) return Task.CompletedTask;
        HasLoadedPeriod = false;
        _period = period;
        OnPropertyChanged(nameof(Period));
        Entries = [];
        TotalCount = 0;
        Page = 1;
        return LoadPageAsync(1);
    }

    [RelayCommand]
    private Task LastMonthAsync()
    {
        if (IsBusy) return Task.CompletedTask;
        var today = StoreDateTime.StoreToday;
        var firstOfThisMonth = new DateTime(today.Year, today.Month, 1);
        FromDate = StoreDateTime.AtStoreMidnight(firstOfThisMonth.AddMonths(-1));
        ToDate = StoreDateTime.AtStoreMidnight(firstOfThisMonth.AddDays(-1));
        return ApplyPeriodAsync();
    }

    [RelayCommand]
    private Task ReloadAsync() => LoadPageAsync(Page);

    [RelayCommand]
    private Task PreviousAsync() => Page > 1 ? LoadPageAsync(Page - 1) : Task.CompletedTask;

    [RelayCommand]
    private Task NextAsync() => Page * PageSize < TotalCount ? LoadPageAsync(Page + 1) : Task.CompletedTask;

    private async Task LoadPageAsync(int requestedPage)
    {
        var generation = ++_loadGeneration;
        var pageSize = PageSize;
        IsBusy = true;
        ErrorMessage = null;
        SelectedEntry = null;
        try
        {
            var result = await api.GetCustomerLedgerAsync(Summary.CustomerId, _period.From, _period.To, requestedPage, pageSize);
            if (generation != _loadGeneration) return;
            var lastPage = Math.Max(1, (int)Math.Ceiling(result.TotalCount / (double)pageSize));
            if (requestedPage > lastPage)
            {
                await LoadPageAsync(lastPage);
                return;
            }
            Summary = result.Summary;
            Entries = result.Items;
            Page = result.Page;
            TotalCount = result.TotalCount;
            HasLoadedPeriod = true;
        }
        catch (Exception exception) when (exception is ApiClientException or HttpRequestException or TaskCanceledException)
        {
            if (generation == _loadGeneration)
                ErrorMessage = UserFacingErrors.Get(exception, "The customer ledger could not be loaded.");
        }
        finally
        {
            if (generation == _loadGeneration) IsBusy = false;
        }
    }

    internal async Task ExportAsync(IStorageProvider storage, string format)
    {
        if (!CanExport) return;
        IsExporting = true;
        var (from, to) = _period;
        var excel = format == "xlsx";
        try
        {
            var statement = await api.GetCustomerStatementAsync(Summary.CustomerId, from, to);
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save statement of account",
                SuggestedFileName = Path.ChangeExtension(StatementOfAccountViewModel.BuildSuggestedFileName(statement), format),
                FileTypeChoices = [new FilePickerFileType(excel ? "Excel workbook" : "PDF document") { Patterns = [$"*.{format}"] }]
            });
            if (file is null) return;
            await using var output = await file.OpenWriteAsync();
            if (output.CanSeek) output.SetLength(0);
            if (excel) ReportExportService.ExportCustomerStatementExcel(statement, output);
            else StatementOfAccountPdfService.Export(statement, output);
            notifications.ShowSuccess("SOA exported", "The statement was saved.");
        }
        catch (Exception exception) when (exception is ApiClientException or HttpRequestException or TaskCanceledException or IOException)
        {
            notifications.ShowError("SOA export failed", UserFacingErrors.Get(exception, "The statement could not be exported."));
        }
        finally { IsExporting = false; }
    }
}
