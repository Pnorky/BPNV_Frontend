using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using AvaloniaApp.Services;
using AvaloniaApp.Views.Dialogs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AvaloniaApp.ViewModels;

public sealed record ProductTypeFilterOption(string Label, ApiInventoryItemType? ItemType)
{
    public override string ToString() => Label;
}

public partial class ProductCatalogViewModel : ObservableObject
{
    private readonly StoreApiClient _api;
    private readonly INotificationService _notifications;
    private IReadOnlyList<ProductResponse> _products = [];

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private IReadOnlyList<ProductResponse> _filteredProducts = [];
    [ObservableProperty] private string _statusMessage = "Loading database products...";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private ProductTypeFilterOption? _selectedTypeFilter;

    public IReadOnlyList<ProductTypeFilterOption> TypeFilters { get; } =
    [
        new("All item types", null),
        new("Merchandise", ApiInventoryItemType.Merchandise),
        new("Consumables", ApiInventoryItemType.Consumable),
        new("Supplies", ApiInventoryItemType.Supply)
    ];

    public ProductCatalogViewModel(StoreApiClient api, INotificationService notifications)
    {
        _api = api;
        _notifications = notifications;
        SelectedTypeFilter = TypeFilters[0];
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedTypeFilterChanged(ProductTypeFilterOption? value) => ApplyFilter();

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (IsBusy) return;
        StatusMessage = "Loading database products...";
        IsBusy = true;
        IsLoading = true;
        try
        {
            var page = await _api.GetProductsAsync(includeInactive: true, pageSize: 200);
            _products = page.Items;
            ApplyFilter();
            StatusMessage = $"Showing {_products.Count} of {page.TotalCount} database products.";
        }
        catch (Exception exception) when (exception is ApiClientException or HttpRequestException or TaskCanceledException)
        {
            StatusMessage = exception is HttpRequestException ? "Cannot reach the store API." : exception.Message;
            _products = [];
            ApplyFilter();
        }
        finally
        {
            IsLoading = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task EditAsync(ProductResponse? product)
    {
        if (product is null || IsBusy) return;
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
        {
            ShowError("Product not updated", "The edit dialog could not be opened.");
            return;
        }

        var previousStatus = StatusMessage;
        IsBusy = true;
        StatusMessage = "Loading active suppliers...";
        try
        {
            var suppliersTask = _api.GetSuppliersAsync();
            var categoriesTask = _api.GetManagedCategoriesAsync(ApiManagedCategoryKind.Product);
            var reportCategoriesTask = _api.GetManagedCategoriesAsync(ApiManagedCategoryKind.SalesReport);
            await Task.WhenAll(suppliersTask, categoriesTask, reportCategoriesTask);
            var suppliers = await suppliersTask;
            StatusMessage = previousStatus;
            IsBusy = false;
            var dialog = new ProductEditDialog(new ProductEditViewModel(product, suppliers, (await categoriesTask).Select(item => item.Name).ToArray(), (await reportCategoriesTask).Select(item => item.Name).ToArray()));
            var request = await dialog.ShowDialog<UpdateProductRequest?>(owner);
            if (request is null) return;

            if (request.IsSellable.HasValue && request.IsSellable.Value != product.IsSellable)
            {
                var confirmation = new ConfirmDialog();
                confirmation.SetConfirmation(
                    "Change POS availability?",
                    request.IsSellable.Value
                        ? $"Make {product.Name} sellable and visible in POS?"
                        : $"Make {product.Name} internal-only and remove it from POS? Existing stock and history are preserved.",
                    "Change availability");
                await confirmation.ShowDialog(owner);
                if (!confirmation.Confirmed) return;
            }

            IsBusy = true;
            StatusMessage = $"Updating {product.Name}...";
            var updated = await _api.UpdateProductAsync(product.Id, request);
            IsBusy = false;
            await LoadAsync();
            StatusMessage = $"{updated.Name} was updated.";
            _notifications.ShowSuccess("Product updated", StatusMessage);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowError("Product not updated", FailureMessage(exception));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task LabelsAsync(ProductResponse? product)
    {
        if (product is null || !product.IsActive || IsBusy) return;
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        await new ProductLabelDialog(new ProductLabelViewModel(product, _api, _notifications)).ShowDialog(owner);
        await LoadAsync();
    }

    [RelayCommand]
    private async Task DeactivateAsync(ProductResponse? product)
    {
        if (product is null || !product.IsActive || IsBusy) return;
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return;
        var dialog = new ConfirmDialog();
        dialog.SetConfirmation(
            "Deactivate product",
            $"Deactivate {product.Name}? It will be removed from active sales and receiving choices, but its stock and history will be preserved.",
            "Deactivate");
        await dialog.ShowDialog(owner);
        if (!dialog.Confirmed) return;

        await ChangeActivityAsync(product, activate: false);
    }

    [RelayCommand]
    private Task ReactivateAsync(ProductResponse? product) =>
        product is null || product.IsActive ? Task.CompletedTask : ChangeActivityAsync(product, activate: true);

    private async Task ChangeActivityAsync(ProductResponse product, bool activate)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            StatusMessage = $"{(activate ? "Reactivating" : "Deactivating")} {product.Name}...";
            if (activate)
                await _api.ReactivateProductAsync(product.Id);
            else
                await _api.DeactivateProductAsync(product.Id);
            IsBusy = false;
            await LoadAsync();
            StatusMessage = $"{product.Name} was {(activate ? "reactivated" : "deactivated")}.";
            _notifications.ShowSuccess(activate ? "Product reactivated" : "Product deactivated", StatusMessage);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowError(activate ? "Product not reactivated" : "Product not deactivated", FailureMessage(exception));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RecordStockCountAsync(ProductResponse? product)
    {
        if (product?.CanRecordStockCount != true || IsBusy) return;
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner })
        {
            ShowError("Stock count not recorded", "The stock count dialog could not be opened.");
            return;
        }

        var model = new StockCountViewModel(_products, product);
        var request = await new StockCountDialog(model).ShowDialog<RecordStockCountRequest?>(owner);
        if (request is null || model.SelectedProduct is null || model.SelectedLocation is null || model.Variance is not int variance) return;

        var confirmation = new ConfirmDialog();
        confirmation.SetConfirmation(
            "Record physical stock count?",
            $"Set {model.SelectedProduct.Name} {model.SelectedLocation.Label} stock from {model.CurrentQuantity:N0} to {request.CountedQuantity:N0}. This records a {variance:+#;-#;0} adjustment in movement history.",
            "Record count");
        await confirmation.ShowDialog(owner);
        if (!confirmation.Confirmed) return;

        IsBusy = true;
        StatusMessage = $"Recording stock count for {model.SelectedProduct.Name}...";
        try
        {
            var result = await _api.RecordStockCountAsync(request);
            IsBusy = false;
            await LoadAsync();
            StatusMessage = $"Stock count recorded. {result.Location} changed from {result.PreviousQuantity:N0} to {result.CountedQuantity:N0}.";
            _notifications.ShowSuccess("Stock count recorded", StatusMessage);
        }
        catch (Exception exception) when (IsApiFailure(exception))
        {
            ShowError("Stock count not recorded", FailureMessage(exception));
        }
        finally
        {
            IsBusy = false;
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
                    product.Category.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    product.Units.Any(unit => unit.Barcode?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)))
            .Where(product => SelectedTypeFilter?.ItemType is null || product.ItemType == SelectedTypeFilter.ItemType)
            .OrderBy(product => product.Name)
            .ToList();
    }

    private void ShowError(string title, string message)
    {
        StatusMessage = message;
        _notifications.ShowError(title, message);
    }

    private static bool IsApiFailure(Exception exception) =>
        exception is ApiClientException or HttpRequestException or TaskCanceledException;

    private static string FailureMessage(Exception exception) => exception switch
    {
        HttpRequestException => "Cannot reach the store API.",
        TaskCanceledException => "The store API did not respond in time.",
        _ => exception.Message
    };
}
