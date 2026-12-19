using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class ReportsViewModel : ObservableObject
{
    private readonly StoreApiClient _api;

    [ObservableProperty] private ApiReportSnapshot? _snapshot;
    [ObservableProperty] private IReadOnlyList<TopProductResponse> _topProducts = [];
    [ObservableProperty] private IReadOnlyList<ReportSaleResponse> _recentSales = [];
    [ObservableProperty] private IReadOnlyList<InventoryReportProductResponse> _inventoryItems = [];
    [ObservableProperty] private IReadOnlyList<SupplierOrderResponse> _orderSummaries = [];
    [ObservableProperty] private string _exportStatus = "";
    [ObservableProperty] private string _statusMessage = "Loading reports...";
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private DateTimeOffset? _fromDate = StoreDateTime.AtStoreMidnight(StoreDateTime.StoreToday);
    [ObservableProperty] private DateTimeOffset? _toDate = StoreDateTime.AtStoreMidnight(StoreDateTime.StoreToday);
    [ObservableProperty] private string _selectedCustomerType = "All sales";
    [ObservableProperty] private int _selectedReportTabIndex;

    public IReadOnlyList<string> CustomerTypeOptions { get; } = ["All sales", "Regular"];
    public bool IsSalesReportTab => SelectedReportTabIndex == 0;
    public bool IsInventoryReportTab => SelectedReportTabIndex == 1;
    public bool IsOrderReportTab => SelectedReportTabIndex == 2;
    public bool HasReportFilters => IsSalesReportTab;
    private ReportExportArea ExportArea => SelectedReportTabIndex switch
    {
        1 => ReportExportArea.Inventory,
        2 => ReportExportArea.Orders,
        _ => ReportExportArea.Sales
    };

    public string GrossSalesDisplay => $"₱{Snapshot?.Sales.Summary.GrossSales ?? 0:N2}";
    public string TodaySalesDisplay => $"₱{Snapshot?.Sales.Summary.TodaySales ?? 0:N2}";
    public int Transactions => Snapshot?.Sales.Summary.Transactions ?? 0;
    public int UnitsSold => Snapshot?.Sales.Summary.UnitsSold ?? 0;
    public int LowStockItems => Snapshot?.Inventory.Summary.LowStockItems ?? 0;
    public string InventoryValueDisplay => $"₱{Snapshot?.Inventory.Summary.InventoryValue ?? 0:N2}";
    public int DisplayUnits => Snapshot?.Inventory.Summary.DisplayUnits ?? 0;
    public int BodegaUnits => Snapshot?.Inventory.Summary.BodegaUnits ?? 0;
    public int TotalInventoryUnits => Snapshot?.Inventory.Summary.TotalInventoryUnits ?? 0;
    public int MerchandiseCount => Snapshot?.Inventory.Summary.MerchandiseCount ?? 0;
    public int ConsumableCount => Snapshot?.Inventory.Summary.ConsumableCount ?? 0;
    public int SupplyCount => Snapshot?.Inventory.Summary.SupplyCount ?? 0;
    public int SuppliersToOrder => Snapshot?.Orders.Summary.SuppliersToOrder ?? 0;
    public int ProductsToOrder => Snapshot?.Orders.Summary.ProductsToOrder ?? 0;
    public int SuggestedOrderUnits => Snapshot?.Orders.Summary.SuggestedOrderUnits ?? 0;

    public ReportsViewModel(StoreApiClient api)
    {
        _api = api;
        _ = RefreshAsync();
    }

    partial void OnSelectedReportTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsSalesReportTab));
        OnPropertyChanged(nameof(IsInventoryReportTab));
        OnPropertyChanged(nameof(IsOrderReportTab));
        OnPropertyChanged(nameof(HasReportFilters));
    }

    [RelayCommand]
    private async Task ClearReportFilters()
    {
        FromDate = StoreDateTime.AtStoreMidnight(StoreDateTime.StoreToday);
        ToDate = StoreDateTime.AtStoreMidnight(StoreDateTime.StoreToday);
        SelectedCustomerType = "All sales";
        await RefreshAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        ErrorMessage = null;
        StatusMessage = "Loading reports...";
        try
        {
            var (fromUtc, toUtcExclusive) = StoreDateTime.GetUtcDateRange(FromDate, ToDate);
            var customerType = SelectedCustomerType == "Regular" ? ApiCustomerType.Regular : (ApiCustomerType?)null;
            var salesTask = _api.GetSalesReportAsync(fromUtc, toUtcExclusive, customerType);
            var inventoryTask = _api.GetInventoryReportAsync();
            var ordersTask = _api.GetOrderReportAsync();
            await Task.WhenAll(salesTask, inventoryTask, ordersTask);

            Snapshot = new ApiReportSnapshot(
                await salesTask,
                await inventoryTask,
                await ordersTask);
            TopProducts = Snapshot.Sales.TopProducts;
            RecentSales = Snapshot.Sales.RecentSales;
            InventoryItems = Snapshot.Inventory.Products;
            OrderSummaries = Snapshot.Orders.Suppliers;
            StatusMessage = "Reports are up to date.";
            NotifySummaryChanged();
        }
        catch (Exception exception) when (exception is ApiClientException or HttpRequestException or TaskCanceledException)
        {
            Snapshot = null;
            TopProducts = [];
            RecentSales = [];
            InventoryItems = [];
            OrderSummaries = [];
            ErrorMessage = UserFacingErrors.Get(exception, "The report could not be loaded. Please try again.");
            StatusMessage = ErrorMessage;
            NotifySummaryChanged();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ExportPdf()
    {
        if (Snapshot is null)
        {
            ExportStatus = "Load the reports before exporting.";
            return;
        }

        var file = await SelectExportFileAsync("Export PDF report", BuildExportFileName("pdf"), "PDF report", "*.pdf");
        if (file is null) return;

        try
        {
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            ReportExportService.ExportPdf(Snapshot, stream, ExportArea);
            ExportStatus = "PDF report exported successfully.";
        }
        catch (Exception exception)
        {
            ExportStatus = $"PDF export failed: {UserFacingErrors.Get(exception, "The PDF could not be created. Please try again.")}";
        }
    }

    [RelayCommand]
    private async Task ExportExcel()
    {
        if (Snapshot is null)
        {
            ExportStatus = "Load the reports before exporting.";
            return;
        }

        var file = await SelectExportFileAsync("Export Excel report", BuildExportFileName("xlsx"), "Excel workbook", "*.xlsx");
        if (file is null) return;

        try
        {
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0);
            ReportExportService.ExportExcel(Snapshot, stream, ExportArea);
            ExportStatus = "Excel report exported successfully.";
        }
        catch (Exception exception)
        {
            ExportStatus = $"Excel export failed: {UserFacingErrors.Get(exception, "The Excel file could not be created. Please try again.")}";
        }
    }

    private void NotifySummaryChanged()
    {
        OnPropertyChanged(nameof(GrossSalesDisplay));
        OnPropertyChanged(nameof(TodaySalesDisplay));
        OnPropertyChanged(nameof(Transactions));
        OnPropertyChanged(nameof(UnitsSold));
        OnPropertyChanged(nameof(LowStockItems));
        OnPropertyChanged(nameof(InventoryValueDisplay));
        OnPropertyChanged(nameof(DisplayUnits));
        OnPropertyChanged(nameof(BodegaUnits));
        OnPropertyChanged(nameof(TotalInventoryUnits));
        OnPropertyChanged(nameof(MerchandiseCount));
        OnPropertyChanged(nameof(ConsumableCount));
        OnPropertyChanged(nameof(SupplyCount));
        OnPropertyChanged(nameof(SuppliersToOrder));
        OnPropertyChanged(nameof(ProductsToOrder));
        OnPropertyChanged(nameof(SuggestedOrderUnits));
    }

    private string BuildExportFileName(string extension)
    {
        var reportName = SelectedReportTabIndex switch
        {
            1 => "inventory-summary",
            2 => "order-summary",
            _ => "sales-summary"
        };
        var datePart = SelectedReportTabIndex is 1 or 2
            ? null
            : FromDate is null && ToDate is null
                ? "all-dates"
                : $"{FromDate?.ToString("yyyy-MM-dd") ?? "start"}-to-{ToDate?.ToString("yyyy-MM-dd") ?? "today"}";
        var filterPart = SelectedReportTabIndex switch
        {
            0 => SelectedCustomerType == "All sales" ? "all-sales" : SelectedCustomerType.ToLowerInvariant(),
            _ => "all"
        };
        var fileName = datePart is null
            ? $"BPNV-{reportName}-{filterPart}"
            : $"BPNV-{reportName}-{datePart}-{filterPart}";
        foreach (var character in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(character, '-');
        return $"{fileName}.{extension}";
    }

    private static async Task<IStorageFile?> SelectExportFileAsync(
        string title,
        string suggestedFileName,
        string fileTypeName,
        string pattern)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } window })
            return null;

        return await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            DefaultExtension = Path.GetExtension(suggestedFileName).TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(fileTypeName) { Patterns = [pattern] }]
        });
    }
}
