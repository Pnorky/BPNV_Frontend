using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.Dialogs;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

internal sealed class OilServiceEstimateView : UserControl
{
    public OilServiceEstimateView()
    {
        var customer = SearchSelect<CustomerResponse>("Select customer", "Customers", "SelectedCustomer",
            item => $"{item.AccountNumber} · {item.Name}", item => item.SearchText, wrap: true);
        var vehicle = SearchSelect<CustomerVehicleResponse>("Select vehicle", "Vehicles", "SelectedVehicle",
            item => item.PlateOrUnitNumber);
        var service = Choice("ServiceType", new[] { ApiOilServiceType.ChangeOil, ApiOilServiceType.TransmissionDialysis },
            item => item == ApiOilServiceType.ChangeOil ? "Change Oil" : "Transmission Dialysis");

        var barcode = Input("Barcode", "Scan a store product barcode", 64);
        barcode.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter || DataContext is not OilServiceEstimateViewModel viewModel ||
                !viewModel.ScanCommand.CanExecute(null)) return;
            viewModel.ScanCommand.Execute(null);
            args.Handled = true;
        };
        var product = SearchSelect<PosProductResponse>("Select product", "Catalog", "SelectedProduct",
            item => $"{item.Name} · {item.Sku}");
        var unit = SearchSelect<ProductUnitResponse>("Select unit", "Units", "SelectedUnit",
            item => $"{item.Label} · ₱{item.RegularPrice:N2}");
        var productCount = Number("ProductCount", int.MaxValue);

        var material = Input("MaterialDescription", "Description", 200);
        var materialUnit = Input("MaterialUnit", "Unit", 30);
        var materialQuantity = Number("MaterialQuantity", 999999999999999.99m, "0.00");
        materialQuantity.Minimum = materialQuantity.Increment = 0.01m;

        var discount = new CheckBox { Content = "Apply discount" };
        discount.Bind(ToggleButton.IsCheckedProperty, TwoWay("ApplyDiscount"));
        var discountType = Choice("DiscountType", Enum.GetValues<ApiOilServiceDiscountType>(),
            item => item == ApiOilServiceDiscountType.Percentage ? "Percentage" : "Fixed peso amount");
        var scope = Choice("DiscountScope", Enum.GetValues<ApiOilServiceDiscountScope>(),
            item => item == ApiOilServiceDiscountScope.ServiceOnly ? "Service only" : "Service and products");
        var discountFields = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Row("*,*,*", discountType, scope, Number("DiscountValue", 999999999999999.999m, "0.###")),
                Input("DiscountReason", "Reason for discount", 500)
            }
        };
        discountFields.Bind(IsVisibleProperty, new Binding("ApplyDiscount"));

        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        status.Bind(TextBlock.TextProperty, new Binding("Message"));
        var total = new TextBlock { Classes = { "h3" }, TextWrapping = TextWrapping.Wrap };
        total.Bind(TextBlock.TextProperty, new Binding("QuoteSummary"));
        total.Bind(IsVisibleProperty, new Binding("HasQuote"));
        var quoteLines = new PagedTable { ItemName = "priced product", ItemNamePlural = "priced products", MinTableWidth = 600 };
        quoteLines.Bind(PagedTable.ItemsSourceProperty, new Binding("Quote.Products"));
        quoteLines.Bind(IsVisibleProperty, new Binding("HasQuote"));
        quoteLines.Columns.Add(PagedTableColumn.Create<OilServiceQuotedProduct, string>("PRODUCT", item => $"{item.Product} · {item.Unit}"));
        quoteLines.Columns.Add(PagedTableColumn.Create<OilServiceQuotedProduct, int>("QUANTITY", item => item.Count));
        quoteLines.Columns.Add(CustomerRunningBalancesView.Money<OilServiceQuotedProduct>("UNIT PRICE", item => item.UnitPrice));
        quoteLines.Columns.Add(CustomerRunningBalancesView.Money<OilServiceQuotedProduct>("DISCOUNT", item => item.DiscountAmount));
        quoteLines.Columns.Add(CustomerRunningBalancesView.Money<OilServiceQuotedProduct>("NET AMOUNT", item => item.NetAmount));

        var post = new ActionButton("Post PO job", ActionButtonVariant.Primary);
        post.Bind(ContentProperty, new Binding(nameof(OilServiceEstimateViewModel.PostButtonText)));
        post.Bind(IsEnabledProperty, new Binding(nameof(OilServiceEstimateViewModel.CanPostPurchaseOrder)));
        post.Click += async (_, _) =>
        {
            if (DataContext is not OilServiceEstimateViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner ||
                !viewModel.TryPreparePurchaseOrder(out var request)) return;
            var confirm = new ConfirmDialog();
            confirm.SetConfirmation("Post Oil Service job to PO?",
                $"{viewModel.QuoteSummary}\nPO {request.PurchaseOrderNumber}. This records an account charge and deducts the store products used.",
                "Post PO job");
            await confirm.ShowDialog(owner);
            if (confirm.Confirmed) await viewModel.PostPurchaseOrderAsync(request);
        };
        var poFields = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Row("*,*", Input("PurchaseOrderNumber", "Required PO number", 100),
                    Input("Odometer", "Odometer, whole number (optional)", 10)),
                Input("JobNote", "Service note (optional)", 500)
            }
        };
        poFields.Bind(IsVisibleProperty, new Binding(nameof(OilServiceEstimateViewModel.ShowPurchaseOrder)));
        var quickCreate = QuickCreate();
        quickCreate.Bind(IsVisibleProperty, new Binding(nameof(OilServiceEstimateViewModel.CanManageCustomers)));
        var draft = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    Card("Customer and vehicle",
                        new TextBlock { Text = "Prepare the job, calculate the estimate, then post it to an authorized purchase order.", TextWrapping = TextWrapping.Wrap },
                        Row("*,Auto", Input("CustomerSearch", "Search customer name or account", 200),
                            Button("Find customers", "FindCustomersCommand")),
                         customer,
                         Row("*,*", vehicle, service),
                         quickCreate),
                    Card("Customer-supplied materials",
                        new TextBlock { Text = "Recorded in this draft at no charge." },
                        Row("2*,*,*,Auto", material, materialQuantity, materialUnit, Button("Add material", "AddMaterialCommand")),
                        DraftList<OilServiceEstimateMaterial>("Materials", "SelectedMaterial",
                            item => $"{item.Description} · {item.Quantity:0.##} {item.Unit}"),
                        Button("Remove selected material", "RemoveMaterialCommand")),
                    Card("Store products used",
                        Row("*,Auto", barcode, Button("Add scanned product", "ScanCommand")),
                        Row("*,Auto", Input("ProductSearch", "Search product name or SKU", 200),
                            Button("Find products", "FindProductsCommand")),
                        Row("2*,*,*,Auto", product, unit, productCount, Button("Add product", "AddSelectedProductCommand")),
                        DraftList<OilServiceEstimateProduct>("Products", "SelectedDraftProduct",
                            item => $"{item.Name} × {item.Count}"),
                        Button("Remove selected product", "RemoveProductCommand")),
                    Card("Estimate", discount, discountFields, Button("Calculate estimate", "PreviewCommand", ActionButtonVariant.Primary),
                        total, quoteLines, poFields)
                }
            };
        draft.Bind(IsEnabledProperty, new Binding("!IsDraftLocked"));
        Content = new ScrollViewer
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel
            {
                Margin = new Thickness(0, 16, 0, 24), Spacing = 14,
                Children = { draft, Card("Complete job", status, post) }
            }
        };
    }

    private static Control QuickCreate()
    {
        var toggle = new CheckBox { Content = "Add a customer or vehicle" };
        var fields = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Row("*,*", Input("NewCustomerName", "New customer name", 200), Input("NewPhone", "Phone number", 50)),
                Row("*,*", Input("NewPlate", "Plate or unit number", 50),
                    Input("NewVehicleDescription", "Vehicle description (optional)", 160)),
                Row("*,*,*", Input("NewBillingAddress", "Billing address (optional)", 500),
                    Input("NewContactPerson", "Contact person (optional)", 160), Input("NewEmail", "Email (optional)", 254)),
                Row("Auto,Auto", Button("Create customer and vehicle", "CreateCustomerAndVehicleCommand"),
                    Button("Add vehicle to selected account", "CreateVehicleCommand"))
            }
        };
        fields.Bind(IsEnabledProperty, new Binding("!IsCreating"));
        fields.Bind(IsVisibleProperty, new Binding(nameof(CheckBox.IsChecked)) { Source = toggle });
        return new StackPanel { Spacing = 8, Children = { toggle, fields } };
    }

    private static SearchableSelect SearchSelect<T>(string label, string items, string selection,
        Func<T, string> display, Func<T, string>? search = null, bool wrap = false) where T : class
    {
        var control = new SearchableSelect
        {
            PlaceholderText = label,
            SearchTextSelector = item => item is T value ? (search ?? display)(value) : "",
            ItemTemplate = new FuncDataTemplate<T>((value, _) => new TextBlock
            {
                Text = value is null ? "" : display(value),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
            })
        };
        control.Bind(SearchableSelect.ItemsSourceProperty, new Binding(items));
        control.Bind(SearchableSelect.SelectedItemProperty, TwoWay(selection));
        return control;
    }

    private static SelectDropdown Choice<T>(string path, T[] items, Func<T, string> display) where T : struct
    {
        var control = new SelectDropdown
        {
            ItemsSource = items,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<T>((value, _) => new TextBlock { Text = display(value) })
        };
        control.Bind(SelectDropdown.SelectedItemProperty, TwoWay(path));
        return control;
    }

    private static ListBox DraftList<T>(string items, string selection, Func<T, string> display) where T : class
    {
        var list = new ListBox
        {
            MaxHeight = 150,
            ItemTemplate = new FuncDataTemplate<T>((value, _) => new TextBlock { Text = value is null ? "" : display(value) })
        };
        list.Bind(ItemsControl.ItemsSourceProperty, new Binding(items));
        list.Bind(SelectingItemsControl.SelectedItemProperty, TwoWay(selection));
        return list;
    }

    private static TextBox Input(string path, string hint, int maxLength)
    {
        var input = new TextBox { Classes = { "form-input" }, PlaceholderText = hint, MaxLength = maxLength };
        input.Bind(TextBox.TextProperty, TwoWay(path));
        return input;
    }

    private static NumberField Number(string path, decimal max, string format = "0")
    {
        var field = new NumberField { Minimum = 0, Maximum = max, FormatString = format };
        field.Bind(NumberField.ValueProperty, TwoWay(path));
        Avalonia.Automation.AutomationProperties.SetName(field, path is "DiscountValue" ? "Discount value" : "Quantity");
        return field;
    }

    private static ActionButton Button(string label, string command, ActionButtonVariant variant = ActionButtonVariant.Secondary)
    {
        var button = new ActionButton(label, variant);
        button.Bind(ActionButton.CommandProperty, new Binding(command));
        return button;
    }

    private static Binding TwoWay(string path) => new(path) { Mode = BindingMode.TwoWay };

    private static Grid Row(string widths, params Control[] controls)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(widths), ColumnSpacing = 8 };
        for (var i = 0; i < controls.Length; i++)
        {
            Grid.SetColumn(controls[i], i);
            grid.Children.Add(controls[i]);
        }
        return grid;
    }

    private static Border Card(string heading, params Control[] children)
    {
        var stack = new StackPanel { Spacing = 10, Children = { new TextBlock { Classes = { "h2" }, Text = heading } } };
        foreach (var child in children) stack.Children.Add(child);
        var border = new Border { Classes = { "theme-card" }, Padding = new Thickness(16), Child = stack };
        border.BindResource(Border.BackgroundProperty, "Card");
        return border;
    }
}
