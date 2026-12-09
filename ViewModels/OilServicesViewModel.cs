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

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CustomerSuppliedPreview), nameof(HasUnsavedRates), nameof(ShowPricingPreview))]
    private decimal _customerSuppliedLaborPrice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(StoreProductPreview), nameof(HasUnsavedRates), nameof(ShowPricingPreview))]
    private decimal _storeProductLaborPrice;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DialysisPreview), nameof(HasUnsavedRates), nameof(ShowPricingPreview))]
    private decimal _transmissionDialysisPrice;
    [ObservableProperty] private string _statusMessage = "Loading Oil Service rates...";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SavedRateStatus))] private string _versionDisplay = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates), nameof(SavedRateStatus), nameof(ShowPricingPreview))]
    private bool _isLoadingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates))] private bool _isSavingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditRates), nameof(SavedRateStatus), nameof(ShowPricingPreview))]
    private ulong? _expectedVersion;

    public bool IsBusy => IsLoadingRates || IsSavingRates;
    public bool CanEditRates => !IsBusy && ExpectedVersion.HasValue;
    public bool HasUnsavedRates => (CustomerSuppliedLaborPrice, StoreProductLaborPrice, TransmissionDialysisPrice) != _savedRates;
    public bool ShowPricingPreview => !IsLoadingRates && (ExpectedVersion.HasValue || HasUnsavedRates);
    public string SavedRateStatus => IsLoadingRates ? "Checking saved rates…" : ExpectedVersion switch
    {
        0 => "Rates not set up",
        null => "Saved version unavailable",
        _ => VersionDisplay
    };

    public string CustomerSuppliedPreview => FormatPreviewRate(CustomerSuppliedLaborPrice);
    public string StoreProductPreview => FormatPreviewRate(StoreProductLaborPrice, allowZero: true);
    public string DialysisPreview => FormatPreviewRate(TransmissionDialysisPrice);
    public OilServiceEstimateViewModel Estimate { get; }
    public OilServiceHistoryViewModel History { get; }

    public OilServicesViewModel(StoreApiClient api, INotificationService notifications)
    {
        _api = api;
        _notifications = notifications;
        Estimate = new(api);
        History = new(api);
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy) return;
        IsLoadingRates = true;
        ExpectedVersion = null;
        VersionDisplay = "";
        StatusMessage = "Loading Oil Service rates...";
        try
        {
            Apply(await _api.GetOilServiceSettingsAsync(cancellationToken));
            StatusMessage = "Oil Service rates loaded.";
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.NotFound &&
            exception.Problem?.Title == "Oil Service rates not configured")
        {
            _savedRates = default;
            OnPropertyChanged(nameof(HasUnsavedRates));
            ExpectedVersion = 0;
            StatusMessage = "Enter the initial rates for Change Oil and Transmission Dialysis.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "Oil Service rates could not be loaded.");
        }
        finally { IsLoadingRates = false; }
    }

    public bool TryPrepareSave(out SaveOilServiceSettingsRequest request)
    {
        request = new(CustomerSuppliedLaborPrice, StoreProductLaborPrice, TransmissionDialysisPrice,
            ExpectedVersion.GetValueOrDefault());
        if (!CanEditRates) return false;
        if (IsRate(CustomerSuppliedLaborPrice) && CustomerSuppliedLaborPrice > 0 &&
            IsRate(TransmissionDialysisPrice) && TransmissionDialysisPrice > 0 &&
            IsRate(StoreProductLaborPrice) && StoreProductLaborPrice <= CustomerSuppliedLaborPrice)
            return true;

        StatusMessage = "Enter rates with up to two decimal places. Customer-supplied labor and dialysis must be " +
            "greater than zero. Store-product labor may be zero and cannot exceed customer-supplied labor.";
        return false;
    }

    public async Task SaveAsync(SaveOilServiceSettingsRequest request)
    {
        if (!CanEditRates || ExpectedVersion != request.ExpectedVersion) return;
        IsSavingRates = true;
        StatusMessage = "Saving Oil Service rates...";
        try
        {
            Apply(await _api.SaveOilServiceSettingsAsync(request));
            StatusMessage = "Oil Service rates saved.";
            _notifications.ShowSuccess("Rates saved", "The new rates apply to future jobs.");
        }
        catch (ApiClientException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            ExpectedVersion = null;
            StatusMessage = "The rates changed on the server. Reload the saved rates before trying again.";
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            StatusMessage = UserFacingErrors.Get(exception, "Oil Service rates could not be saved.");
        }
        finally { IsSavingRates = false; }
    }

    private void Apply(OilServiceSettingsResponse settings)
    {
        ApplyRates(settings.ChangeOilCustomerSuppliedLaborPrice, settings.ChangeOilStoreProductLaborPrice,
            settings.TransmissionDialysisServicePrice);
        VersionDisplay = $"Version {settings.Version} · Updated {StoreDateTime.FormatUtc(settings.UpdatedAtUtc)}";
        ExpectedVersion = settings.Version;
    }

    private void ApplyRates(decimal customerSupplied, decimal storeProduct, decimal dialysis)
    {
        _savedRates = (customerSupplied, storeProduct, dialysis);
        CustomerSuppliedLaborPrice = customerSupplied;
        StoreProductLaborPrice = storeProduct;
        TransmissionDialysisPrice = dialysis;
        OnPropertyChanged(nameof(HasUnsavedRates));
        OnPropertyChanged(nameof(ShowPricingPreview));
    }

    private static string FormatPreviewRate(decimal rate, bool allowZero = false) =>
        IsRate(rate) && (allowZero || rate > 0) ? $"₱{rate:N2}" : "—";

    private static bool IsRate(decimal amount) => amount is >= 0 and <= MaximumRate && decimal.Round(amount, 2) == amount;
    private static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
}
