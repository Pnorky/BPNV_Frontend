using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Net;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using AvaloniaApp.Services;
using AvaloniaApp.Views.Dialogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class ApiCartLine(PosProductResponse product, ProductUnitResponse unit) : ObservableObject
{
    [ObservableProperty] private int _count = 1;

    public PosProductResponse Product { get; } = product;
    public ProductUnitResponse Unit { get; } = unit;
    public Guid UnitId => Unit.Id;
    public string ProductName => Product.Name;
    public string UnitLabel => Unit.Label;
    public int BasePieceQuantity => Count * Unit.PiecesPerUnit;
    public decimal UnitPrice => Unit.RegularPrice;
    public decimal Amount => Count * UnitPrice;
    public string UnitPriceDisplay => $"₱{UnitPrice:N2}";
    public string AmountDisplay => $"₱{Amount:N2}";
    public string ConversionDisplay => Unit.PiecesPerUnit == 1 ? "1 piece each" : $"{Unit.PiecesPerUnit} pieces each";

    partial void OnCountChanged(int value) => NotifyTotals();

    private void NotifyTotals()
    {
        OnPropertyChanged(nameof(BasePieceQuantity));
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(UnitPriceDisplay));
        OnPropertyChanged(nameof(AmountDisplay));
    }

}

public partial class SalesViewModel : ObservableObject, IDisposable
{
    private readonly StoreApiClient _api;
    private readonly INotificationService _notifications;
    private IReadOnlyList<PosProductResponse> _products = [];
    private Guid? _idempotencyKey;
    private bool _suppressCartMutation;

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _scannerText = "";
    [ObservableProperty] private IReadOnlyList<PosProductResponse> _filteredProducts = [];
    [ObservableProperty] private string _statusMessage = "Loading the current POS catalog...";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isCatalogLoading;

    public ObservableCollection<ApiCartLine> Cart { get; } = [];
    public TransactionDiscountViewModel Discount { get; } = new();
    public string CartSummary
    {
        get
        {
            if (Cart.Count == 0) return "No units added";
            var units = Cart.Sum(line => line.Count);
            var pieces = Cart.Sum(line => line.BasePieceQuantity);
            return $"{units} {(units == 1 ? "unit" : "units")} / {pieces} {(pieces == 1 ? "piece" : "pieces")}";
        }
    }
    public decimal Subtotal => Cart.Sum(line => line.Amount);
    public decimal Total => Subtotal - Discount.Amount(Subtotal);
    public string TotalDisplay => $"₱{Total:N2}";
    public string DiscountSummary => Discount.ApplyDiscount
        ? Discount.Validate(Subtotal) ?? $"Subtotal ₱{Subtotal:N2} · Discount ₱{Discount.Amount(Subtotal):N2}"
        : "";
    public bool ShowDiscountSummary => Discount.ApplyDiscount;
    public event EventHandler? ScannerFocusRequested;

    public SalesViewModel(StoreApiClient api, INotificationService notifications)
    {
        _api = api;
        _notifications = notifications;
        Cart.CollectionChanged += OnCartChanged;
        Discount.PropertyChanged += OnDiscountChanged;
        _ = LoadCatalogAsync();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    public async Task LoadCatalogAsync()
    {
        if (IsBusy) return;
        StatusMessage = "Loading the current POS catalog...";
        IsBusy = true;
        IsCatalogLoading = true;
        try
        {
            await RefreshCatalogCoreAsync();
            StatusMessage = $"Loaded {_products.Count} sellable database products. Scan a barcode or add a base piece.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = FailureMessage(exception);
        }
        finally
        {
            IsCatalogLoading = false;
            IsBusy = false;
            RequestScannerFocus();
        }
    }

    public async Task ScanBarcodeAsync()
    {
        if (IsBusy) return;
        var barcode = ScannerText.Trim();
        if (barcode.Length == 0)
        {
            RequestScannerFocus();
            return;
        }

        StatusMessage = "Looking up the exact barcode...";
        IsBusy = true;
        try
        {
            var product = await _api.GetProductByBarcodeAsync(barcode);
            if (product.SelectedUnit is null)
                StatusMessage = "The API did not return a selected unit for that barcode.";
            else
                AddUnit(product, product.SelectedUnit);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = FailureMessage(exception);
        }
        finally
        {
            ScannerText = "";
            IsBusy = false;
            RequestScannerFocus();
        }
    }

    [RelayCommand]
    private void AddProduct(PosProductResponse? product)
    {
        if (product is null) return;
        var piece = product.Units.FirstOrDefault(unit => unit.IsBasePiece && unit.IsActive);
        if (piece is null)
        {
            StatusMessage = $"{product.Name} has no active base-piece unit.";
            return;
        }
        AddUnit(product, piece);
        RequestScannerFocus();
    }

    [RelayCommand]
    private void DecreaseQuantity(ApiCartLine? line)
    {
        if (line is null) return;
        if (line.Count == 1) Cart.Remove(line);
        else line.Count--;
        MarkCartChanged();
        NotifyCartTotals();
        RequestScannerFocus();
    }

    [RelayCommand]
    private void IncreaseQuantity(ApiCartLine? line)
    {
        if (line is null) return;
        if (!CanSetCount(line, line.Count + 1, out var message))
        {
            StatusMessage = message;
            return;
        }
        line.Count++;
        MarkCartChanged();
        NotifyCartTotals();
        RequestScannerFocus();
    }

    [RelayCommand]
    private void RemoveLine(ApiCartLine? line)
    {
        if (line is not null) Cart.Remove(line);
        RequestScannerFocus();
    }

    [RelayCommand]
    private void ClearSale()
    {
        Cart.Clear();
        Discount.Clear();
        StatusMessage = "Sale cleared.";
        RequestScannerFocus();
    }

    [RelayCommand]
    private async Task CompleteSaleAsync()
    {
        if (IsBusy) return;
        if (Cart.Count == 0)
        {
            ShowError("Sale not completed", "Add at least one unit before completing the sale.");
            return;
        }

        if (Discount.Validate(Subtotal) is { } discountError)
        {
            ShowError("Check the discount", discountError);
            return;
        }
        var discount = Discount.ToRequest();

        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
        {
            ShowError("Payment unavailable", "Cannot open checkout payment because the main application window is unavailable.");
            return;
        }

        var payment = await new PaymentDialog(isEmployeeSale: false)
        {
            DataContext = new PaymentDialogViewModel(Total, false)
        }.ShowDialog<PaymentDialogResult?>(owner);
        if (payment is null)
        {
            StatusMessage = "Payment cancelled. The sale remains in the cart.";
            RequestScannerFocus();
            return;
        }

        _idempotencyKey ??= Guid.NewGuid();
        StatusMessage = "Checking prices and stock, then completing the sale...";
        IsBusy = true;
        try
        {
            var sale = await _api.CreateSaleAsync(new CreateSaleRequest(
                _idempotencyKey.Value,
                ApiCustomerType.Regular,
                payment.PaymentMethod,
                Cart.Select(line => new CreateSaleLineRequest(line.UnitId, line.Count)).ToArray(),
                Reference: payment.Reference,
                Discount: discount));
            _suppressCartMutation = true;
            Cart.Clear();
            Discount.Clear();
            _suppressCartMutation = false;
            _idempotencyKey = null;
            var paymentDescription = sale.PaymentMethod switch
            {
                ApiPaymentMethod.Cash => "cash payment",
                ApiPaymentMethod.GCash => "GCash payment",
                _ => "payment"
            };
            StatusMessage = $"{sale.SaleNumber} completed with {paymentDescription}. Total: ₱{sale.Total:N2}{(sale.IsIdempotentReplay ? " (confirmed retry)" : "")}.";
            _notifications.ShowSuccess("Sale completed", StatusMessage);
            await TryRefreshCatalogAsync();
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            ShowError("Sale not completed", exception.Message);
            await TryRefreshCatalogAsync();
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowError("Sale not completed", FailureMessage(exception));
        }
        finally
        {
            _suppressCartMutation = false;
            IsBusy = false;
            RequestScannerFocus();
        }
    }

    private void AddUnit(PosProductResponse product, ProductUnitResponse unit)
    {
        if (unit.RegularPrice < 0)
        {
            StatusMessage = $"{product.Name} has an invalid selling price.";
            return;
        }

        var existing = Cart.FirstOrDefault(line => line.UnitId == unit.Id);
        if (existing is not null)
        {
            if (!CanSetCount(existing, existing.Count + 1, out var message))
            {
                StatusMessage = message;
                return;
            }
            existing.Count++;
        }
        else
        {
            var line = new ApiCartLine(product, unit);
            if (!CanSetCount(line, 1, out var message))
            {
                StatusMessage = message;
                return;
            }
            line.PropertyChanged += OnCartLineChanged;
            Cart.Add(line);
        }
        MarkCartChanged();
        NotifyCartTotals();
        StatusMessage = $"Added {product.Name}, {unit.Label} ({unit.PiecesPerUnit} base piece{(unit.PiecesPerUnit == 1 ? "" : "s")}).";
    }

    private bool CanSetCount(ApiCartLine line, int count, out string message)
    {
        var otherPieces = Cart.Where(item => item.Product.Id == line.Product.Id && !ReferenceEquals(item, line))
            .Sum(item => item.BasePieceQuantity);
        var requested = otherPieces + checked(count * line.Unit.PiecesPerUnit);
        if (requested <= line.Product.DisplayStock)
        {
            message = "";
            return true;
        }
        message = $"{line.Product.Name} has {line.Product.DisplayStock} base pieces on display; this cart would require {requested}.";
        return false;
    }

    private async Task RefreshCatalogCoreAsync()
    {
        var page = await _api.GetPosProductsAsync(pageSize: 200);
        _products = page.Items;
        ApplyFilter();
    }

    private async Task TryRefreshCatalogAsync()
    {
        try
        {
            await RefreshCatalogCoreAsync();
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage += " Catalog refresh failed: " + FailureMessage(exception);
        }
    }

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        FilteredProducts = (search.Length == 0
                ? _products
                : _products.Where(product =>
                    product.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    product.Sku.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    product.SupplierName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    product.Units.Any(unit => unit.Barcode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)))
            .OrderBy(product => product.Name)
            .ToList();
    }

    private void OnCartChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (ApiCartLine line in e.OldItems) line.PropertyChanged -= OnCartLineChanged;
        MarkCartChanged();
        NotifyCartTotals();
    }

    private void OnCartLineChanged(object? sender, PropertyChangedEventArgs e) => NotifyCartTotals();
    private void OnDiscountChanged(object? sender, PropertyChangedEventArgs e)
    {
        MarkCartChanged();
        NotifyCartTotals();
    }
    private void MarkCartChanged() { if (!_suppressCartMutation) _idempotencyKey = null; }
    private void NotifyCartTotals()
    {
        OnPropertyChanged(nameof(CartSummary));
        OnPropertyChanged(nameof(TotalDisplay));
        OnPropertyChanged(nameof(DiscountSummary));
        OnPropertyChanged(nameof(ShowDiscountSummary));
    }
    private void RequestScannerFocus() => ScannerFocusRequested?.Invoke(this, EventArgs.Empty);
    public void Dispose()
    {
        foreach (var line in Cart) line.PropertyChanged -= OnCartLineChanged;
        Cart.CollectionChanged -= OnCartChanged;
        Discount.PropertyChanged -= OnDiscountChanged;
    }
    private void ShowError(string title, string message)
    {
        StatusMessage = message;
        _notifications.ShowError(title, message);
    }
    private static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
    private static string FailureMessage(Exception exception) => exception is HttpRequestException
        ? "Cannot reach the store API."
        : exception is TaskCanceledException ? "The store API did not respond in time." : exception.Message;
}
