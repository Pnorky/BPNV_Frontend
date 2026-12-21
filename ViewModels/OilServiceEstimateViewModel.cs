using System.Collections.ObjectModel;
using System.Globalization;
using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public sealed record OilServiceEstimateProduct(Guid UnitId, string Name, int Count);
public sealed record OilServiceEstimateMaterial(string Description, decimal Quantity, string Unit);

public partial class OilServiceEstimateViewModel(StoreApiClient api, bool canManageCustomers = true) : ObservableObject
{
    private int _vehicleRequest;
    private int _draftVersion;
    private CreateOilServicePurchaseOrderRequest? _pendingPurchaseOrder;

    [ObservableProperty] private string? _newCustomerName;
    [ObservableProperty] private string? _newPhone;
    [ObservableProperty] private string? _newBillingAddress;
    [ObservableProperty] private string? _newContactPerson;
    [ObservableProperty] private string? _newEmail;
    [ObservableProperty] private string? _newPlate;
    [ObservableProperty] private string? _newVehicleDescription;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPostPurchaseOrder))] private bool _isCreating;
    [ObservableProperty] private string? _barcode;
    [ObservableProperty] private bool _showProductSearch;
    [ObservableProperty] private IReadOnlyList<CustomerResponse> _customers = [];
    [ObservableProperty] private CustomerResponse? _selectedCustomer;
    [ObservableProperty] private IReadOnlyList<CustomerVehicleResponse> _vehicles = [];
    [ObservableProperty] private CustomerVehicleResponse? _selectedVehicle;
    [ObservableProperty] private IReadOnlyList<PosProductResponse> _catalog = [];
    [ObservableProperty] private PosProductResponse? _selectedProduct;
    [ObservableProperty] private IReadOnlyList<ProductUnitResponse> _units = [];
    [ObservableProperty] private ProductUnitResponse? _selectedUnit;
    [ObservableProperty] private decimal _productCount = 1;
    [ObservableProperty] private string? _materialDescription;
    [ObservableProperty] private string? _materialUnit;
    [ObservableProperty] private decimal _materialQuantity = 1;
    [ObservableProperty] private ApiOilServiceType _serviceType;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPostPurchaseOrder))]
    private string? _purchaseOrderNumber;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanPostPurchaseOrder))]
    private string? _odometer;
    [ObservableProperty] private string? _jobNote;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDraftLocked), nameof(CanPostPurchaseOrder))]
    private bool _isPosting;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DiscountActionText))] private bool _applyDiscount;
    [ObservableProperty] private ApiOilServiceDiscountType _discountType;
    [ObservableProperty] private decimal _discountValue;
    [ObservableProperty] private string? _discountReason;
    [ObservableProperty] private string _message = "Select a customer and vehicle to estimate service charges.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasQuote), nameof(QuoteSummary), nameof(CanPostPurchaseOrder), nameof(ShowPurchaseOrder))]
    private OilServiceQuoteResponse? _quote;

    public ObservableCollection<OilServiceEstimateProduct> Products { get; } = [];
    public ObservableCollection<OilServiceEstimateMaterial> Materials { get; } = [];
    public bool CanManageCustomers { get; } = canManageCustomers;
    public string DiscountActionText => ApplyDiscount ? "Remove discount" : "Add discount";
    public bool HasQuote => Quote is not null;
    public bool ShowPurchaseOrder => Quote is { AllowPurchaseOrders: true, Total: > 0 };
    public bool IsDraftLocked => IsPosting || _pendingPurchaseOrder is not null;
    public bool CanPostPurchaseOrder => !IsPosting && !IsCreating && (_pendingPurchaseOrder is not null ||
        (ShowPurchaseOrder && !string.IsNullOrWhiteSpace(PurchaseOrderNumber) && TryReadOdometer(out _)));
    public string PostButtonText => _pendingPurchaseOrder is null ? "Post PO job" : "Retry the same PO job";
    public string QuoteSummary => Quote is not { } quote ? "" :
        $"{PricingLabel(quote.PricingMode)} · Fee ₱{quote.ServicePrice:N2} · Products ₱{quote.ProductSubtotal:N2}" +
        $" · Discount ₱{quote.DiscountAmount:N2} · Estimated total ₱{quote.Total:N2}";

    partial void OnSelectedCustomerChanged(CustomerResponse? value)
    {
        SelectedVehicle = null;
        Vehicles = [];
        var request = ++_vehicleRequest;
        InvalidateQuote();
        if (value is not null) _ = LoadVehiclesAsync(value.Id, request);
    }

    partial void OnSelectedProductChanged(PosProductResponse? value)
    {
        Units = value?.Units.Where(unit => unit.IsActive).ToArray() ?? [];
        SelectedUnit = Units.FirstOrDefault(unit => unit.Id == value?.SelectedUnit?.Id) ?? Units.FirstOrDefault();
    }

    partial void OnSelectedVehicleChanged(CustomerVehicleResponse? value) => InvalidateQuote();
    partial void OnServiceTypeChanged(ApiOilServiceType value) => InvalidateQuote();
    partial void OnApplyDiscountChanged(bool value) => InvalidateQuote();
    partial void OnDiscountTypeChanged(ApiOilServiceDiscountType value) => InvalidateQuote();
    partial void OnDiscountValueChanged(decimal value) => InvalidateQuote();
    partial void OnDiscountReasonChanged(string? value) => InvalidateQuote();

    internal async Task SearchCustomersAsync(string search, CancellationToken cancellationToken)
    {
        Customers = [];
        try
        {
            if (search.Length > 0) await Task.Delay(200, cancellationToken);
            var page = await api.GetCustomersAsync(search, cancellationToken: cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Customers = page.Items;
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (!cancellationToken.IsCancellationRequested)
                Message = UserFacingErrors.Get(exception, "Customers could not be loaded.");
        }
    }

    [RelayCommand]
    private Task CreateCustomerAndVehicleAsync() => CreateVehicleForAsync(createCustomer: true);

    [RelayCommand]
    private Task CreateVehicleAsync() => CreateVehicleForAsync(createCustomer: false);

    internal async Task SearchProductsAsync(string search, CancellationToken cancellationToken)
    {
        Catalog = [];
        try
        {
            if (search.Length > 0) await Task.Delay(200, cancellationToken);
            var page = await api.GetPosProductsAsync(search, cancellationToken: cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Catalog = page.Items;
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (!cancellationToken.IsCancellationRequested)
                Message = UserFacingErrors.Get(exception, "Products could not be loaded.");
        }
    }

    [RelayCommand]
    private async Task ScanAsync()
    {
        if (string.IsNullOrWhiteSpace(Barcode)) return;
        var barcode = Barcode.Trim();
        try
        {
            var product = await api.GetProductByBarcodeAsync(barcode);
            if (IsDraftLocked) return;
            if (product.SelectedUnit is not { IsActive: true } unit)
            {
                ShowProductSearch = true;
                Message = "No active unit matches this barcode. Search by product name or SKU.";
                return;
            }
            if (AddProduct(product, unit, 1) && Barcode?.Trim() == barcode) Barcode = null;
        }
        catch (ApiClientException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            ShowProductSearch = true;
            Message = "Barcode not found. Search by product name or SKU.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            Message = UserFacingErrors.Get(exception, "The barcode could not be looked up.");
        }
    }

    [RelayCommand]
    private void AddSelectedProduct()
    {
        if (SelectedProduct is not { } product || SelectedUnit is not { } unit ||
            ProductCount < 1 || ProductCount > int.MaxValue || decimal.Truncate(ProductCount) != ProductCount)
        {
            Message = "Select a product and enter a positive whole quantity.";
            return;
        }
        if (AddProduct(product, unit, (int)ProductCount))
        {
            Barcode = null;
            ProductCount = 1;
            SelectedProduct = null;
            ShowProductSearch = false;
        }
    }

    [RelayCommand]
    private void RemoveProduct(OilServiceEstimateProduct? product)
    {
        if (product is not null && Products.Remove(product)) InvalidateQuote();
    }

    [RelayCommand]
    private void AddMaterial()
    {
        if (Materials.Count >= 100)
        {
            Message = "A job can have up to 100 customer-supplied material lines.";
            return;
        }
        if (string.IsNullOrWhiteSpace(MaterialDescription) || string.IsNullOrWhiteSpace(MaterialUnit) ||
            MaterialQuantity is <= 0 or > 999999999999999.99m || decimal.Round(MaterialQuantity, 2) != MaterialQuantity)
        {
            Message = "Enter a description, a positive quantity with up to two decimal places, and a unit for the customer material.";
            return;
        }
        Materials.Add(new(MaterialDescription.Trim(), MaterialQuantity, MaterialUnit.Trim()));
        MaterialDescription = MaterialUnit = null;
        MaterialQuantity = 1;
        Message = "Customer material added at no charge.";
    }

    [RelayCommand]
    private void RemoveMaterial(OilServiceEstimateMaterial? material)
    {
        if (material is not null) Materials.Remove(material);
    }

    [RelayCommand]
    private void ToggleDiscount() => ApplyDiscount = !ApplyDiscount;

    [RelayCommand]
    private async Task PreviewAsync()
    {
        if (SelectedCustomer is not { } customer || SelectedVehicle is not { } vehicle)
        {
            Message = "Select an active customer and vehicle.";
            return;
        }
        if (ApplyDiscount && (DiscountValue <= 0 || string.IsNullOrWhiteSpace(DiscountReason)))
        {
            Message = "Enter a positive discount and a reason.";
            return;
        }
        var request = BuildQuoteRequest(customer.Id, vehicle.Id);
        var draft = _draftVersion;
        Quote = null;
        Message = "Calculating the estimate…";
        try
        {
            var quote = await api.QuoteOilServiceAsync(request);
            if (draft != _draftVersion) return;
            Quote = quote;
            Message = quote.Total == 0 ? "Estimate ready · No balance due. No-payment completion is not available yet."
                : quote.AllowPurchaseOrders ? "Estimate ready · Customer is eligible for PO billing."
                : "Estimate ready · This account is not authorized for PO billing.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (draft == _draftVersion)
                Message = UserFacingErrors.Get(exception, "The estimate could not be calculated.");
        }
    }

    internal bool TryPreparePurchaseOrder(out CreateOilServicePurchaseOrderRequest request)
    {
        request = null!;
        if (!CanPostPurchaseOrder) return false;
        if (_pendingPurchaseOrder is { } pending)
        {
            request = pending;
            return true;
        }
        if (SelectedCustomer is not { } customer || SelectedVehicle is not { } vehicle ||
            string.IsNullOrWhiteSpace(PurchaseOrderNumber) || !TryReadOdometer(out var odometer))
            return false;
        request = new(Guid.NewGuid(), BuildQuoteRequest(customer.Id, vehicle.Id), PurchaseOrderNumber.Trim(), odometer, JobNote,
            Materials.Select(item => new OilServiceMaterialResponse(item.Description, item.Quantity, item.Unit)).ToArray());
        return true;
    }

    internal async Task PostPurchaseOrderAsync(CreateOilServicePurchaseOrderRequest request)
    {
        if (!CanPostPurchaseOrder || (_pendingPurchaseOrder is not null && _pendingPurchaseOrder != request)) return;
        _pendingPurchaseOrder = request;
        IsPosting = true;
        Message = "Posting the Oil Service job and its account charge…";
        try
        {
            var details = await api.CreateOilServicePurchaseOrderAsync(request);
            _pendingPurchaseOrder = null;
            SelectedCustomer = null;
            ApplyDiscount = false;
            DiscountType = ApiOilServiceDiscountType.Percentage;
            DiscountValue = 0;
            DiscountReason = null;
            Products.Clear();
            Materials.Clear();
            Barcode = null;
            ShowProductSearch = false;
            PurchaseOrderNumber = Odometer = JobNote = null;
            Message = $"Posted {details.Job.JobNumber} · {details.ChargeNumber} · ₱{details.Job.Total:N2}.";
        }
        catch (ApiClientException exception) when ((int)exception.StatusCode is >= 400 and < 500 &&
                   exception.StatusCode != System.Net.HttpStatusCode.RequestTimeout)
        {
            _pendingPurchaseOrder = null;
            Message = UserFacingErrors.Get(exception, "The PO job was not posted.");
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            Message = "The result could not be confirmed. Retry the same PO job to avoid recording it twice.";
        }
        finally
        {
            IsPosting = false;
            OnPropertyChanged(nameof(PostButtonText));
        }
    }

    private OilServiceQuoteRequest BuildQuoteRequest(Guid customer, Guid vehicle) => new(customer, vehicle, ServiceType,
        Products.Select(line => new OilServiceQuoteProductRequest(line.UnitId, line.Count)).ToArray(),
        ApplyDiscount ? new(DiscountType, ApiOilServiceDiscountScope.ServiceAndProducts, DiscountValue, DiscountReason!.Trim()) : null);

    private bool TryReadOdometer(out uint? odometer)
    {
        odometer = null;
        if (string.IsNullOrWhiteSpace(Odometer)) return true;
        if (!uint.TryParse(Odometer.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
        odometer = value;
        return true;
    }

    private bool AddProduct(PosProductResponse product, ProductUnitResponse unit, int count)
    {
        var previous = Products.FirstOrDefault(line => line.UnitId == unit.Id);
        if ((long)(previous?.Count ?? 0) + count > int.MaxValue || (previous is null && Products.Count >= 100))
        {
            Message = "The draft supports up to 100 distinct product units with whole quantities.";
            return false;
        }
        if (previous is null) Products.Add(new(unit.Id, $"{product.Name} · {unit.Label}", count));
        else Products[Products.IndexOf(previous)] = previous with { Count = previous.Count + count };
        InvalidateQuote();
        Message = "Product added. Select Calculate estimate to refresh the total.";
        return true;
    }

    private async Task LoadVehiclesAsync(Guid customerId, int request)
    {
        try
        {
            var vehicles = await api.GetCustomerVehiclesAsync(customerId);
            if (request == _vehicleRequest) Vehicles = vehicles.Where(vehicle => vehicle.IsActive).ToArray();
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            if (request == _vehicleRequest) Message = UserFacingErrors.Get(exception, "Vehicles could not be loaded.");
        }
    }

    private async Task CreateVehicleForAsync(bool createCustomer)
    {
        if (!CanManageCustomers) return;
        if (IsCreating) return;
        if (string.IsNullOrWhiteSpace(NewPlate))
        {
            Message = "Enter a plate or unit number.";
            return;
        }
        var account = createCustomer ? null : SelectedCustomer;
        if (createCustomer && (string.IsNullOrWhiteSpace(NewCustomerName) || string.IsNullOrWhiteSpace(NewPhone)))
        {
            Message = "Enter the customer name and phone number.";
            return;
        }
        if (!createCustomer && account is null)
        {
            Message = "Select the customer who owns this vehicle.";
            return;
        }

        var plate = NewPlate.Trim();
        var vehicleDescription = NewVehicleDescription;
        var customerRequest = new SaveCustomerRequest("", NewCustomerName?.Trim() ?? "", NewBillingAddress,
            NewContactPerson, NewPhone, NewEmail);
        IsCreating = true;
        try
        {
            var duplicates = await api.GetCustomersAsync(includeInactive: true, plateOrUnit: plate);
            if (duplicates.TotalCount > 0)
            {
                var activeMatches = duplicates.Items.Where(customer => customer.IsActive).ToArray();
                if (activeMatches.Length > 0) Customers = activeMatches;
                Message = activeMatches.Length == 0
                    ? "This plate belongs to an inactive account or vehicle. Review it in Customer Accounts."
                    : "This plate already exists. Select a matching customer and their vehicle instead.";
                return;
            }
            if (createCustomer)
            {
                account = await api.CreateCustomerAsync(customerRequest);
                Customers = Customers.Prepend(account).ToArray();
                SelectedCustomer = account;
                NewCustomerName = NewPhone = NewBillingAddress = NewContactPerson = NewEmail = null;
            }

            var vehicle = await api.CreateCustomerVehicleAsync(account!.Id, new(plate, vehicleDescription));
            SelectedCustomer = account;
            var request = ++_vehicleRequest;
            Vehicles = Vehicles.Append(vehicle).DistinctBy(item => item.Id).ToArray();
            SelectedVehicle = vehicle;
            NewPlate = NewVehicleDescription = null;
            Message = "Customer and vehicle ready for the estimate.";
            await LoadVehiclesAsync(account.Id, request);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            var fallback = createCustomer && account is not null
                ? "The account was created. Retry adding the vehicle to the selected account."
                : "The customer or vehicle could not be created.";
            var detail = UserFacingErrors.Get(exception, fallback);
            Message = detail == fallback ? fallback : $"{fallback} {detail}";
        }
        finally { IsCreating = false; }
    }

    private void InvalidateQuote()
    {
        _draftVersion++;
        if (Quote is not null || PreviewCommand.IsRunning)
            Message = "Draft changed. Select Calculate estimate to refresh the total.";
        Quote = null;
    }

    private static bool IsApiFailure(Exception exception) =>
        exception is ApiClientException or HttpRequestException or TaskCanceledException;

    private static string PricingLabel(ApiOilServicePricingMode mode) => mode switch
    {
        ApiOilServicePricingMode.CustomerSupplied => "Customer-supplied Change Oil labor",
        ApiOilServicePricingMode.StoreProducts => "Change Oil labor with store products",
        ApiOilServicePricingMode.AdminFreeLabor => "Change Oil labor waived",
        ApiOilServicePricingMode.DialysisIncludesChangeOil => "Transmission Dialysis includes Change Oil labor",
        _ => "Service fee"
    };
}
