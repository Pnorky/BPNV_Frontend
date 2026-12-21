using System.Net;
using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class OilServicesViewModel : ObservableObject
{
    public const decimal MaximumRate = 9999999999999999.99m;

    private readonly StoreApiClient _api;
    private readonly INotificationService _notifications;
    private (decimal CustomerSupplied, decimal StoreProduct, decimal Dialysis) _savedRates;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnsavedRates), nameof(CanSaveRates), nameof(ShowPricingPreview), nameof(CustomerSuppliedPreview))]
    private decimal _customerSuppliedLaborPrice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnsavedRates), nameof(CanSaveRates), nameof(ShowPricingPreview), nameof(StoreProductPreview))]
    private decimal _storeProductLaborPrice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnsavedRates), nameof(CanSaveRates), nameof(ShowPricingPreview), nameof(DialysisPreview))]
    private decimal _transmissionDialysisPrice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRateMessage))] private string _statusMessage = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SavedRateStatus))] private string _lastUpdatedDisplay = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates), nameof(CanSaveRates), nameof(CanReloadRates), nameof(SavedRateStatus), nameof(ShowPricingPreview))]
    private bool _isLoadingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates), nameof(CanSaveRates), nameof(CanReloadRates))]
    private bool _isSavingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditRates), nameof(CanSaveRates), nameof(CanReloadRates), nameof(SavedRateStatus), nameof(ShowPricingPreview))]
    private ulong? _expectedVersion;

    public bool IsBusy => IsLoadingRates || IsSavingRates;
    public bool CanManageServices { get; }
    public bool CanEditRates => CanManageServices && !IsBusy && ExpectedVersion.HasValue;
    public bool HasUnsavedRates => (CustomerSuppliedLaborPrice, StoreProductLaborPrice, TransmissionDialysisPrice) != _savedRates;
    public bool ShowPricingPreview => !IsLoadingRates && (ExpectedVersion.HasValue || HasUnsavedRates);
    public bool CanSaveRates => CanEditRates && HasUnsavedRates;
    public bool CanReloadRates => CanManageServices && !IsBusy && !ExpectedVersion.HasValue;
    public bool HasRateMessage => StatusMessage.Length > 0;
    public string SavedRateStatus => IsLoadingRates ? "Loading rates…" : ExpectedVersion switch
    {
        0 => "No rates saved",
        null => "Saved rates unavailable",
        _ => LastUpdatedDisplay
    };

    public string CustomerSuppliedPreview => FormatPreviewRate(CustomerSuppliedLaborPrice);
    public string StoreProductPreview => FormatPreviewRate(StoreProductLaborPrice, allowZero: true);
    public string DialysisPreview => FormatPreviewRate(TransmissionDialysisPrice);
    public OilServiceEstimateViewModel Estimate { get; }
    public OilServiceHistoryViewModel History { get; }

    public OilServicesViewModel(StoreApiClient api, INotificationService notifications, bool canManageServices = true)
    {
        _api = api;
        _notifications = notifications;
        CanManageServices = canManageServices;
        Estimate = new(api, canManageServices);
        History = new(api);
        if (CanManageServices) _ = LoadAsync();
    }

    partial void OnCustomerSuppliedLaborPriceChanged(decimal value) => ClearRateMessageOnEdit();
    partial void OnStoreProductLaborPriceChanged(decimal value) => ClearRateMessageOnEdit();
    partial void OnTransmissionDialysisPriceChanged(decimal value) => ClearRateMessageOnEdit();

    private void ClearRateMessageOnEdit()
    {
        if (CanEditRates) StatusMessage = "";
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!CanManageServices || IsBusy) return;
        IsLoadingRates = true;
        ExpectedVersion = null;
        StatusMessage = "";
        try
        {
            Apply(await _api.GetOilServiceSettingsAsync(cancellationToken));
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.NotFound &&
            exception.Problem?.Title == "Oil Service rates not configured")
        {
            _savedRates = default;
            OnPropertyChanged(nameof(HasUnsavedRates));
            OnPropertyChanged(nameof(CanSaveRates));
            ExpectedVersion = 0;
            StatusMessage = "Enter the rates, then select Save rates.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "Couldn’t load rates.");
        }
        finally { IsLoadingRates = false; }
    }

    public bool TryPrepareSave(out SaveOilServiceSettingsRequest request)
    {
        request = new(CustomerSuppliedLaborPrice, StoreProductLaborPrice, TransmissionDialysisPrice,
            ExpectedVersion.GetValueOrDefault());
        if (!CanSaveRates) return false;
        if (IsRate(CustomerSuppliedLaborPrice) && CustomerSuppliedLaborPrice > 0 &&
            IsRate(TransmissionDialysisPrice) && TransmissionDialysisPrice > 0 &&
            IsRate(StoreProductLaborPrice) && StoreProductLaborPrice <= CustomerSuppliedLaborPrice)
            return true;

        StatusMessage = "Use up to two decimal places. The labor rate when customers bring supplies and the dialysis fee must be above ₱0. " +
            "Labor with store products can be ₱0, but can’t cost more than labor when customers bring supplies.";
        return false;
    }

    public async Task SaveAsync(SaveOilServiceSettingsRequest request)
    {
        if (!CanSaveRates || ExpectedVersion != request.ExpectedVersion) return;
        IsSavingRates = true;
        StatusMessage = "Saving rates…";
        try
        {
            Apply(await _api.SaveOilServiceSettingsAsync(request));
            StatusMessage = "Rates saved.";
            _notifications.ShowSuccess("Rates saved", "New jobs will use these rates.");
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            ExpectedVersion = null;
            StatusMessage = "The saved rates have changed. Select Reload rates before trying again.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "Couldn’t save rates.");
        }
        finally { IsSavingRates = false; }
    }

    private void Apply(OilServiceSettingsResponse settings)
    {
        ApplyRates(settings.ChangeOilCustomerSuppliedLaborPrice, settings.ChangeOilStoreProductLaborPrice,
            settings.TransmissionDialysisServicePrice);
        LastUpdatedDisplay = $"Last updated {StoreDateTime.FormatUtc(settings.UpdatedAtUtc)}";
        ExpectedVersion = settings.Version;
    }

    [RelayCommand]
    private void DiscardRates()
    {
        if (!CanSaveRates) return;
        ApplyRates(_savedRates.CustomerSupplied, _savedRates.StoreProduct, _savedRates.Dialysis);
        StatusMessage = "";
    }

    private void ApplyRates(decimal customerSupplied, decimal storeProduct, decimal dialysis)
    {
        _savedRates = (customerSupplied, storeProduct, dialysis);
        CustomerSuppliedLaborPrice = customerSupplied;
        StoreProductLaborPrice = storeProduct;
        TransmissionDialysisPrice = dialysis;
        OnPropertyChanged(nameof(HasUnsavedRates));
        OnPropertyChanged(nameof(CanSaveRates));
        OnPropertyChanged(nameof(ShowPricingPreview));
    }

    private static string FormatPreviewRate(decimal rate, bool allowZero = false) =>
        IsRate(rate) && (allowZero || rate > 0) ? $"₱{rate:N2}" : "—";

    private static bool IsRate(decimal amount) => amount is >= 0 and <= MaximumRate && decimal.Round(amount, 2) == amount;
    private static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
}
