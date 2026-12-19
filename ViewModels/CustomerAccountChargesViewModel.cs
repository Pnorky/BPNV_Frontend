using System.Collections.ObjectModel;
using System.Net;
using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class CustomerAccountChargeLineViewModel : ObservableObject
{
    private readonly Action _changed;
    [ObservableProperty] private string _particular = "";
    [ObservableProperty] private decimal _quantity = 1;
    [ObservableProperty] private string _unit = "";
    [ObservableProperty] private decimal _unitPrice;
    [ObservableProperty] private bool _isRecentlyScanned;
    private int _scanHighlightVersion;

    public ApiCustomerAccountChargeLineSource SourceType { get; }
    public Guid? ProductId { get; }
    public Guid? ProductUnitId { get; }
    public Guid? FuelProductId { get; }
    public string? Sku { get; }
    public string? Barcode { get; }
    public int? PiecesPerUnit { get; }
    public int? DisplayStock { get; }
    public bool IsManual => SourceType == ApiCustomerAccountChargeLineSource.Manual;
    public bool IsLinked => !IsManual;
    public string QuantityFormat => SourceType == ApiCustomerAccountChargeLineSource.Product ? "0" : "0.00";
    public string UnitPriceFormat => SourceType == ApiCustomerAccountChargeLineSource.Product ? "0.00" : "0.000";
    public decimal QuantityIncrement => SourceType == ApiCustomerAccountChargeLineSource.Product ? 1m : 0.01m;
    public string SourceDisplay => SourceType switch
    {
        ApiCustomerAccountChargeLineSource.Product => string.IsNullOrWhiteSpace(Barcode)
            ? $"Catalog product · {Sku} · Display: {DisplayStock} pieces"
            : $"Catalog product · {Sku} · {Barcode} · Display: {DisplayStock} pieces",
        ApiCustomerAccountChargeLineSource.Fuel => "Fuel price · current price snapshot",
        _ => "Manual line"
    };

    public CustomerAccountChargeLineViewModel(Action changed) => _changed = changed;

    private CustomerAccountChargeLineViewModel(Action changed, ApiCustomerAccountChargeLineSource sourceType,
        string particular, string unit, decimal unitPrice, Guid? productId = null, Guid? productUnitId = null,
        Guid? fuelProductId = null, string? sku = null, string? barcode = null, int? piecesPerUnit = null,
        int? displayStock = null)
    {
        _changed = changed;
        SourceType = sourceType;
        _particular = particular;
        _unit = unit;
        _unitPrice = unitPrice;
        ProductId = productId;
        ProductUnitId = productUnitId;
        FuelProductId = fuelProductId;
        Sku = sku;
        Barcode = barcode;
        PiecesPerUnit = piecesPerUnit;
        DisplayStock = displayStock;
    }

    public static CustomerAccountChargeLineViewModel Product(Action changed, PosProductResponse product,
        ProductUnitResponse unit) => new(changed, ApiCustomerAccountChargeLineSource.Product, product.Name,
        unit.Label, unit.RegularPrice, product.Id, unit.Id, sku: product.Sku, barcode: unit.Barcode,
        piecesPerUnit: unit.PiecesPerUnit, displayStock: product.DisplayStock);

    public static CustomerAccountChargeLineViewModel Fuel(Action changed, FuelProductResponse fuel) =>
        new(changed, ApiCustomerAccountChargeLineSource.Fuel, fuel.Name, "L", fuel.CurrentPrice,
            fuelProductId: fuel.Id);

    internal async Task HighlightScanAsync()
    {
        var version = ++_scanHighlightVersion;
        IsRecentlyScanned = true;
        await Task.Delay(1500);
        if (version == _scanHighlightVersion) IsRecentlyScanned = false;
    }

    public decimal Amount
    {
        get
        {
            return TryGetAmount(out var amount) ? amount : 0;
        }
    }
    public string AmountDisplay => $"₱{Amount:N2}";
    public string UnitPriceDisplay => SourceType == ApiCustomerAccountChargeLineSource.Fuel
        ? $"₱{UnitPrice:N3} / L" : $"₱{UnitPrice:N2}";
    public int RequiredBasePieces
    {
        get
        {
            return TryGetRequiredBasePieces(out var quantity) ? quantity : 0;
        }
    }
    public bool IsValid => !string.IsNullOrWhiteSpace(Particular) && Particular.Trim().Length <= 200 &&
        Quantity >= QuantityIncrement && Quantity <= 999999999999999.999m &&
        decimal.Round(Quantity, 2) == Quantity &&
        !string.IsNullOrWhiteSpace(Unit) && Unit.Trim().Length <= 30 && UnitPrice >= 0 &&
        UnitPrice <= 99999999999999.999m &&
        decimal.Round(UnitPrice, SourceType == ApiCustomerAccountChargeLineSource.Product ? 2 : 3) == UnitPrice &&
        TryGetAmount(out _) &&
        (SourceType != ApiCustomerAccountChargeLineSource.Product ||
         TryGetRequiredBasePieces(out var required) && required <= DisplayStock);

    partial void OnParticularChanged(string value) => Notify();
    partial void OnQuantityChanged(decimal value) => Notify();
    partial void OnUnitChanged(string value) => Notify();
    partial void OnUnitPriceChanged(decimal value) => Notify();

    private void Notify()
    {
        OnPropertyChanged(nameof(Amount));
        OnPropertyChanged(nameof(AmountDisplay));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(RequiredBasePieces));
        _changed();
    }
    private bool TryGetAmount(out decimal amount)
    {
        try
        {
            amount = decimal.Round(checked(Quantity * UnitPrice), 2, MidpointRounding.AwayFromZero);
            return amount <= 9999999999999999.99m;
        }
        catch (OverflowException)
        {
            amount = 0;
            return false;
        }
    }
    private bool TryGetRequiredBasePieces(out int quantity)
    {
        quantity = 0;
        if (SourceType != ApiCustomerAccountChargeLineSource.Product || Quantity <= 0 ||
            Quantity != decimal.Truncate(Quantity) || Quantity > int.MaxValue || PiecesPerUnit is not > 0) return false;
        try
        {
            quantity = checked((int)Quantity * PiecesPerUnit.Value);
            return true;
        }
        catch (OverflowException) { return false; }
    }
}

public partial class CustomerAccountChargesViewModel : ObservableObject
{
    private readonly StoreApiClient _api;
    private readonly INotificationService _notifications;
    private readonly SemaphoreSlim _scanGate = new(1);
    private int _pendingScans;
    private Guid _idempotencyKey = Guid.NewGuid();
    private bool _submissionAttempted;
    private int _vehicleLoadVersion;
    private int _historyLoadVersion;
    [ObservableProperty] private IReadOnlyList<CustomerResponse> _customers = [];
    [ObservableProperty] private CustomerResponse? _selectedCustomer;
    [ObservableProperty] private IReadOnlyList<CustomerVehicleResponse> _vehicles = [];
    [ObservableProperty] private CustomerVehicleResponse? _selectedVehicle;
    [ObservableProperty] private IReadOnlyList<PosProductResponse> _products = [];
    [ObservableProperty] private PosProductResponse? _selectedProduct;
    [ObservableProperty] private IReadOnlyList<FuelProductResponse> _fuels = [];
    [ObservableProperty] private FuelProductResponse? _selectedFuel;
    [ObservableProperty] private decimal _fuelLiters = 1;
    [ObservableProperty] private string _scannerText = "";
    [ObservableProperty] private bool _showProductSearchFallback;
    [ObservableProperty] private DateTimeOffset? _chargeDate = StoreDateTime.AtStoreMidnight(StoreDateTime.StoreToday);
    [ObservableProperty] private string _invoiceReference = "";
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private IReadOnlyList<CustomerAccountChargeResponse> _charges = [];
    [ObservableProperty] private CustomerAccountChargeResponse? _selectedCharge;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSavedCharge))] private CustomerAccountChargeResponse? _lastSavedCharge;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasHistoryFilter), nameof(HistoryFilterLabel))]
    private string? _historyChargeNumber;
    [ObservableProperty] private string _voidReason = "";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isHistoryLoading;
    [ObservableProperty] private string? _historyError;
    [ObservableProperty] private int _historyPage = 1;
    [ObservableProperty] private int _historyPageSize = 20;
    [ObservableProperty] private int _historyTotalCount;
    [ObservableProperty] private string _statusMessage = "Select a customer, then scan products or add fuel.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiscountActionText))] private bool _isEditingDiscount;

    public ObservableCollection<CustomerAccountChargeLineViewModel> Lines { get; } = [];
    public TransactionDiscountViewModel Discount { get; } = new();
    public bool CanManageCharges { get; }
    public bool HasSavedCharge => LastSavedCharge is not null;
    public bool HasHistoryFilter => HistoryChargeNumber is not null;
    public string HistoryFilterLabel => $"Showing {HistoryChargeNumber}";
    public bool HasLines => Lines.Count > 0;
    public string DiscountActionText => IsEditingDiscount ? "Done" : Discount.ApplyDiscount ? "Edit discount" : "Add discount";
    public decimal Subtotal
    {
        get
        {
            try { return Lines.Aggregate(0m, (total, line) => checked(total + line.Amount)); }
            catch (OverflowException) { return decimal.MaxValue; }
        }
    }
    public decimal ChargeTotal => Subtotal <= 9999999999999999.99m ? Subtotal - Discount.Amount(Subtotal) : Subtotal;
    public string DiscountSummary => Discount.ApplyDiscount
        ? Discount.Validate(Subtotal) ?? (Subtotal > 9999999999999999.99m ? "Charge subtotal exceeds the supported amount."
            : ChargeTotal <= 0 ? "Charge total after discount must be greater than zero."
            : $"Subtotal ₱{Subtotal:N2} · Discount ₱{Discount.Amount(Subtotal):N2}") : "";
    public bool ShowDiscountSummary => Discount.ApplyDiscount;
    public string ChargeTotalDisplay => $"₱{ChargeTotal:N2}";
    public bool CanSave => !IsBusy && _pendingScans == 0 && SelectedCustomer is { IsActive: true } && ChargeDate.HasValue &&
        InvoiceReference.Trim().Length <= 100 && Lines.Count > 0 &&
        Lines.All(line => line.IsValid) && HasAvailableProductStock() && Subtotal <= 9999999999999999.99m &&
        Discount.Validate(Subtotal) is null && ChargeTotal > 0;
    public bool CanVoid => CanManageCharges && !IsBusy && SelectedCharge?.CanVoid == true && !string.IsNullOrWhiteSpace(VoidReason);
    public bool CanPreviousHistory => !IsHistoryLoading && HistoryPage > 1;
    public bool CanNextHistory => !IsHistoryLoading && HistoryPage * HistoryPageSize < HistoryTotalCount;

    public CustomerAccountChargesViewModel(StoreApiClient api, INotificationService notifications, bool canManageCharges = true)
    {
        _api = api;
        _notifications = notifications;
        CanManageCharges = canManageCharges;
        Discount.PropertyChanged += (_, _) => FormChanged();
        Lines.CollectionChanged += (_, _) => FormChanged();
        _ = LoadAsync();
    }

    partial void OnSelectedCustomerChanged(CustomerResponse? value)
    {
        SelectedVehicle = null;
        Vehicles = [];
        var loadVersion = ++_vehicleLoadVersion;
        FormChanged();
        if (value is not null) _ = LoadVehiclesAsync(value.Id, loadVersion);
    }
    partial void OnSelectedVehicleChanged(CustomerVehicleResponse? value) => FormChanged();
    partial void OnChargeDateChanged(DateTimeOffset? value) => FormChanged();
    partial void OnInvoiceReferenceChanged(string value) => FormChanged();
    partial void OnNoteChanged(string value) => FormChanged();
    partial void OnScannerTextChanged(string value)
    {
        if (value.Length > 0) ShowProductSearchFallback = false;
    }
    partial void OnIsBusyChanged(bool value) { NotifyForm(); NotifyVoid(); }
    partial void OnHistoryPageSizeChanged(int value) { HistoryPage = 1; _ = LoadHistoryAsync(); }
    partial void OnIsHistoryLoadingChanged(bool value) => NotifyHistoryPaging();
    partial void OnSelectedChargeChanged(CustomerAccountChargeResponse? value) => NotifyVoid();
    partial void OnVoidReasonChanged(string value) => NotifyVoid();

    [RelayCommand]
    private void AddLine()
    {
        if (CanManageCharges && !IsBusy) Lines.Add(new CustomerAccountChargeLineViewModel(FormChanged));
    }

    [RelayCommand]
    private void ToggleDiscountEditor()
    {
        if (IsEditingDiscount)
        {
            if (Discount.Validate(Subtotal) is not null) return;
            IsEditingDiscount = false;
            return;
        }
        Discount.ApplyDiscount = true;
        IsEditingDiscount = true;
    }

    [RelayCommand]
    private void RemoveDiscount()
    {
        Discount.Clear();
        IsEditingDiscount = false;
    }

    [RelayCommand]
    private void AddSelectedProduct()
    {
        if (IsBusy || SelectedProduct is null) return;
        var unit = SelectedProduct.Units.FirstOrDefault(value => value.IsBasePiece && value.IsActive);
        if (unit is null)
        {
            ShowLineError($"{SelectedProduct.Name} has no active base-piece unit.");
            return;
        }
        if (AddProductLine(SelectedProduct, unit) is not null) SelectedProduct = null;
    }

    [RelayCommand]
    private void AddSelectedFuel()
    {
        if (IsBusy || SelectedFuel is null) return;
        var existing = Lines.FirstOrDefault(line => line.FuelProductId == SelectedFuel.Id);
        var totalLiters = (existing?.Quantity ?? 0) + FuelLiters;
        if (FuelLiters <= 0 || totalLiters > 999999999999999.99m || decimal.Round(totalLiters, 2) != totalLiters ||
            decimal.Round(FuelLiters, 2) != FuelLiters)
        {
            ShowLineError("Enter a positive number of liters with up to two decimal places.");
            return;
        }
        var line = existing ?? CustomerAccountChargeLineViewModel.Fuel(FormChanged, SelectedFuel);
        line.Quantity = totalLiters;
        if (existing is null) Lines.Add(line);
        StatusMessage = $"Added {FuelLiters:0.##} L of {SelectedFuel.Name}.";
        SelectedFuel = null;
        FuelLiters = 1;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task ScanBarcodeAsync()
    {
        var barcode = ScannerText.Trim();
        if (IsBusy || barcode.Length == 0) return;
        ScannerText = "";
        _pendingScans++;
        NotifyForm();
        await _scanGate.WaitAsync();
        try
        {
            ShowProductSearchFallback = false;
            var product = await _api.GetProductByBarcodeAsync(barcode);
            if (product.SelectedUnit is null)
                ShowBarcodeNotFound(barcode);
            else if (AddProductLine(product, product.SelectedUnit) is { } line)
            {
                _ = line.HighlightScanAsync();
                StatusMessage = $"Added {product.Name} ({product.SelectedUnit.Label}).";
            }
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            ShowBarcodeNotFound(barcode);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowLineError(UserFacingErrors.Get(exception, "No active sellable product matches that barcode."));
        }
        finally
        {
            _pendingScans--;
            _scanGate.Release();
            NotifyForm();
        }
    }

    private void ShowBarcodeNotFound(string barcode)
    {
        StatusMessage = $"Barcode {barcode} was not found.";
        ShowProductSearchFallback = true;
    }

    private CustomerAccountChargeLineViewModel? AddProductLine(PosProductResponse product, ProductUnitResponse unit)
    {
        var pieces = Lines.Where(line => line.ProductId == product.Id).Sum(line => (long)line.RequiredBasePieces);
        if (pieces + unit.PiecesPerUnit > product.DisplayStock)
        {
            ShowLineError($"Not enough Display stock for {product.Name}. {product.DisplayStock} pieces available.");
            return null;
        }
        var existing = Lines.FirstOrDefault(line => line.ProductUnitId == unit.Id);
        if (existing is not null)
        {
            existing.Quantity++;
            return existing;
        }
        var line = CustomerAccountChargeLineViewModel.Product(FormChanged, product, unit);
        Lines.Add(line);
        return line;
    }

    [RelayCommand]
    private void RemoveLine(CustomerAccountChargeLineViewModel line) => Lines.Remove(line);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave || SelectedCustomer is null || !ChargeDate.HasValue) return;
        IsBusy = true;
        try
        {
            var request = new CreateCustomerAccountChargeRequest(_idempotencyKey,
                DateOnly.FromDateTime(ChargeDate.Value.Date), InvoiceReference.Trim(), SelectedVehicle?.Id,
                Null(Note), Lines.Select(line => new CreateCustomerAccountChargeLineRequest(
                    line.IsManual ? line.Particular.Trim() : null, line.Quantity,
                    line.IsManual ? line.Unit.Trim() : null, line.IsManual ? line.UnitPrice : null,
                     line.ProductUnitId, line.FuelProductId)).ToArray(), Discount.ToRequest());
            _submissionAttempted = true;
            var charge = await _api.CreateCustomerAccountChargeAsync(SelectedCustomer.Id, request);
            _idempotencyKey = Guid.NewGuid();
            _submissionAttempted = false;
            LastSavedCharge = charge;
            StatusMessage = $"Charge saved · {charge.ChargeNumber} · {charge.TotalDisplay}";
            _notifications.ShowSuccess("Account charge recorded", StatusMessage);
            ResetForm();
            await Task.WhenAll(LoadCustomersAsync(), LoadCatalogAsync(), LoadHistoryAsync());
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "The account charge could not be recorded.");
            _notifications.ShowError("Charge not recorded", StatusMessage);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(CanVoid))]
    private async Task VoidSelectedAsync()
    {
        if (!CanVoid || SelectedCharge is null) return;
        IsBusy = true;
        try
        {
            var charge = await _api.VoidCustomerAccountChargeAsync(SelectedCharge.Id,
                new VoidCustomerAccountChargeRequest(VoidReason.Trim()));
            StatusMessage = $"Voided {charge.ChargeNumber}.";
            _notifications.ShowSuccess("Account charge voided", StatusMessage);
            VoidReason = "";
            SelectedCharge = null;
            await Task.WhenAll(LoadCustomersAsync(), LoadCatalogAsync(), LoadHistoryAsync());
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "The account charge could not be voided.");
            _notifications.ShowError("Charge not voided", StatusMessage);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private Task RetryHistoryAsync() => LoadHistoryAsync();

    internal Task ViewSavedChargeAsync()
    {
        if (LastSavedCharge is not { } charge) return Task.CompletedTask;
        HistoryChargeNumber = charge.ChargeNumber;
        HistoryPage = 1;
        return LoadHistoryAsync();
    }

    [RelayCommand]
    private Task ClearHistoryFilterAsync()
    {
        HistoryChargeNumber = null;
        HistoryPage = 1;
        SelectedCharge = null;
        return LoadHistoryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanPreviousHistory))]
    private async Task PreviousHistoryAsync()
    {
        if (!CanPreviousHistory) return;
        HistoryPage--;
        await LoadHistoryAsync();
    }

    [RelayCommand(CanExecute = nameof(CanNextHistory))]
    private async Task NextHistoryAsync()
    {
        if (!CanNextHistory) return;
        HistoryPage++;
        await LoadHistoryAsync();
    }

    private async Task LoadAsync()
    {
        await Task.WhenAll(LoadCustomersAsync(), LoadCatalogAsync(), LoadHistoryAsync());
    }

    private async Task LoadCatalogAsync()
    {
        try
        {
            var productsTask = _api.GetPosProductsAsync(pageSize: 200);
            var fuelsTask = _api.GetFuelsAsync(pageSize: 100);
            await Task.WhenAll(productsTask, fuelsTask);
            Products = (await productsTask).Items.OrderBy(product => product.Name).ToArray();
            Fuels = (await fuelsTask).Items.Where(fuel => fuel.IsActive).OrderBy(fuel => fuel.SortOrder).ToArray();
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowLineError(UserFacingErrors.Get(exception, "Products and fuel prices could not be loaded."));
        }
    }

    private async Task LoadCustomersAsync()
    {
        try
        {
            var selectedId = SelectedCustomer?.Id;
            var response = await _api.GetCustomersAsync(pageSize: 100);
            Customers = response.Items.Where(customer => customer.IsActive).OrderBy(customer => customer.Name).ToArray();
            SelectedCustomer = Customers.FirstOrDefault(customer => customer.Id == selectedId) ?? SelectedCustomer;
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "Customers could not be loaded.");
        }
    }

    private async Task LoadVehiclesAsync(Guid customerId, int loadVersion)
    {
        try
        {
            var vehicles = (await _api.GetCustomerVehiclesAsync(customerId)).Where(vehicle => vehicle.IsActive).ToArray();
            if (loadVersion == _vehicleLoadVersion && SelectedCustomer?.Id == customerId) Vehicles = vehicles;
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            _notifications.ShowError("Vehicles unavailable", UserFacingErrors.Get(exception, "Customer vehicles could not be loaded."));
        }
    }

    private async Task LoadHistoryAsync()
    {
        var request = ++_historyLoadVersion;
        var chargeNumber = HistoryChargeNumber;
        IsHistoryLoading = true;
        HistoryError = null;
        try
        {
            var response = await _api.GetCustomerAccountChargesAsync(search: chargeNumber, page: HistoryPage, pageSize: HistoryPageSize);
            if (request != _historyLoadVersion) return;
            Charges = response.Items;
            HistoryTotalCount = response.TotalCount;
            if (chargeNumber is not null)
                SelectedCharge = Charges.FirstOrDefault(charge => charge.ChargeNumber == chargeNumber);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (request == _historyLoadVersion)
                HistoryError = UserFacingErrors.Get(exception, "Account charge history could not be loaded.");
        }
        finally
        {
            if (request == _historyLoadVersion)
            {
                IsHistoryLoading = false;
                NotifyHistoryPaging();
            }
        }
    }

    private void ResetForm()
    {
        RemoveDiscount();
        InvoiceReference = Note = "";
        SelectedVehicle = null;
        SelectedFuel = null;
        FuelLiters = 1;
        SelectedProduct = null;
        ScannerText = "";
        ShowProductSearchFallback = false;
        Lines.Clear();
    }
    private void NotifyForm()
    {
        OnPropertyChanged(nameof(ChargeTotal));
        OnPropertyChanged(nameof(ChargeTotalDisplay));
        OnPropertyChanged(nameof(DiscountSummary));
        OnPropertyChanged(nameof(ShowDiscountSummary));
        OnPropertyChanged(nameof(DiscountActionText));
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }
    private bool HasAvailableProductStock() => Lines
        .Where(line => line.ProductId.HasValue)
        .GroupBy(line => line.ProductId!.Value)
        .All(group => group.Sum(line => (long)line.RequiredBasePieces) <= group.First().DisplayStock.GetValueOrDefault());

    private void ShowLineError(string message)
    {
        StatusMessage = message;
        _notifications.ShowError("Charge line not added", message);
    }
    private void FormChanged()
    {
        if (_submissionAttempted)
        {
            _idempotencyKey = Guid.NewGuid();
            _submissionAttempted = false;
        }
        NotifyForm();
    }
    private void NotifyVoid()
    {
        OnPropertyChanged(nameof(CanVoid));
        VoidSelectedCommand.NotifyCanExecuteChanged();
    }
    private void NotifyHistoryPaging()
    {
        OnPropertyChanged(nameof(CanPreviousHistory));
        OnPropertyChanged(nameof(CanNextHistory));
        PreviousHistoryCommand.NotifyCanExecuteChanged();
        NextHistoryCommand.NotifyCanExecuteChanged();
    }
    private static string? Null(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
}
