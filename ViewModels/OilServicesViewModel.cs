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

    [ObservableProperty] private decimal _customerSuppliedLaborPrice;
    [ObservableProperty] private decimal _storeProductLaborPrice;
    [ObservableProperty] private decimal _transmissionDialysisPrice;
    [ObservableProperty] private string _statusMessage = "Loading Oil Service rates...";
    [ObservableProperty] private string _versionDisplay = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates))] private bool _isLoadingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEditRates))] private bool _isSavingRates;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanEditRates))] private ulong? _expectedVersion;

    public bool IsBusy => IsLoadingRates || IsSavingRates;
    public bool CanEditRates => !IsBusy && ExpectedVersion.HasValue;

    public OilServicesViewModel(StoreApiClient api, INotificationService notifications)
    {
        _api = api;
        _notifications = notifications;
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
        CustomerSuppliedLaborPrice = settings.ChangeOilCustomerSuppliedLaborPrice;
        StoreProductLaborPrice = settings.ChangeOilStoreProductLaborPrice;
        TransmissionDialysisPrice = settings.TransmissionDialysisServicePrice;
        ExpectedVersion = settings.Version;
        VersionDisplay = $"Version {settings.Version} · Updated {StoreDateTime.FormatUtc(settings.UpdatedAtUtc)}";
    }

    private static bool IsRate(decimal amount) => amount is >= 0 and <= MaximumRate && decimal.Round(amount, 2) == amount;
    private static bool IsApiFailure(Exception exception) => exception is ApiClientException or HttpRequestException or TaskCanceledException;
}
