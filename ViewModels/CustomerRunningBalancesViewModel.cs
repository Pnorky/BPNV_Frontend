using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public partial class CustomerRunningBalancesViewModel(StoreApiClient api, INotificationService notifications) : ObservableObject
{
    private IReadOnlyList<CustomerRunningBalanceResponse> _balances = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFiltered))] private string? _search;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFiltered))] private bool _nonzeroOnly;
    [ObservableProperty] private IReadOnlyList<CustomerRunningBalanceResponse> _rows = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenLedger))] private CustomerRunningBalanceResponse? _selectedAccount;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenLedger))] private bool _isBusy;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanOpenLedger))] private string? _errorMessage;

    public bool IsFiltered => NonzeroOnly || !string.IsNullOrWhiteSpace(Search);
    public bool CanOpenLedger => !IsBusy && ErrorMessage is null && SelectedAccount is not null;

    partial void OnSearchChanged(string? value) => ApplyFilters();
    partial void OnNonzeroOnlyChanged(bool value) => ApplyFilters();

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        ErrorMessage = null;
        SelectedAccount = null;
        try
        {
            _balances = await api.GetRunningBalancesAsync(cancellationToken);
            ApplyFilters();
        }
        catch (Exception exception) when (exception is ApiClientException or HttpRequestException or TaskCanceledException)
        {
            ErrorMessage = UserFacingErrors.Get(exception, "Running balances could not be loaded.");
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        Search = null;
        NonzeroOnly = false;
    }

    internal CustomerLedgerViewModel? CreateLedger()
    {
        if (!CanOpenLedger || SelectedAccount is not { } account)
            return null;
        var today = DateOnly.FromDateTime(StoreDateTime.StoreToday);
        var lastCharge = BusinessDate(account.LastChargeAtUtc) ?? today;
        var lastPayment = BusinessDate(account.LastPaymentAtUtc) ?? today;
        var lastActivity = lastCharge > lastPayment ? lastCharge : lastPayment;
        var through = lastActivity > today ? lastActivity : today;
        return new(api, notifications, account, BusinessDate(account.FirstActivityAtUtc) ?? today, through);
    }

    private void ApplyFilters()
    {
        var search = Search?.Trim() ?? "";
        SelectedAccount = null;
        Rows = _balances.Where(account => (!NonzeroOnly || account.ClosingBalance != 0) &&
            (account.CustomerName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             account.AccountNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             account.VehiclesUsed?.Any(plate => plate.Contains(search, StringComparison.OrdinalIgnoreCase)) == true)).ToArray();
    }

    private static DateOnly? BusinessDate(DateTime? utc) =>
        utc is { } value ? DateOnly.FromDateTime(StoreDateTime.ToStoreTimeFromUtc(value)) : null;
}
