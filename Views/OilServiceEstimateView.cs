using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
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
        customer.SearchAsync = (search, token) => DataContext is OilServiceEstimateViewModel model
            ? model.SearchCustomersAsync(search, token) : Task.CompletedTask;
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
        var product = SearchSelect<PosProductResponse>("Search product name or SKU", "Catalog", "SelectedProduct",
            item => $"{item.Name} · {item.Sku}");
        product.SearchAsync = (search, token) => DataContext is OilServiceEstimateViewModel model
            ? model.SearchProductsAsync(search, token) : Task.CompletedTask;
        var unit = SearchSelect<ProductUnitResponse>("Select unit", "Units", "SelectedUnit",
            item => $"{item.Label} · ₱{item.RegularPrice:N2}");
        var productCount = Number("ProductCount", int.MaxValue);

        var material = Input("MaterialDescription", "Description", 200);
        var materialUnit = Input("MaterialUnit", "Unit", 30);
        var materialQuantity = Number("MaterialQuantity", 999999999999999.99m, "0.00");
        materialQuantity.Minimum = materialQuantity.Increment = 0.01m;

        var discount = Button("Add discount", "ToggleDiscountCommand");
        discount.Bind(ContentProperty, new Binding(nameof(OilServiceEstimateViewModel.DiscountActionText)));
        var discountType = Choice("DiscountType", Enum.GetValues<ApiOilServiceDiscountType>(),
            item => item == ApiOilServiceDiscountType.Percentage ? "Percentage" : "Fixed peso amount");
        var discountFields = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Muted("Applies to the whole job."),
                Row("*,*", discountType, Number("DiscountValue", 999999999999999.999m, "0.###")),
                Input("DiscountReason", "Reason for discount", 500)
            }
        };
        discountFields.Bind(IsVisibleProperty, new Binding("ApplyDiscount"));

        var status = Muted("");
        status.Bind(TextBlock.TextProperty, new Binding("Message"));
        var amounts = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                AmountRow("Labor / service", "Quote.ServicePrice"),
                AmountRow("Store products", "Quote.ProductSubtotal"),
                AmountRow("Discount", "Quote.DiscountAmount", "−₱{0:N2}"),
                new Separator(),
                AmountRow("Estimated total", "Quote.Total", emphasize: true)
            }
        };
        amounts.Bind(IsVisibleProperty, new Binding("HasQuote"));

        var post = new ActionButton("Post PO job", ActionButtonVariant.Primary);
        post.Bind(ContentProperty, new Binding(nameof(OilServiceEstimateViewModel.PostButtonText)));
        post.Bind(IsEnabledProperty, new Binding(nameof(OilServiceEstimateViewModel.CanPostPurchaseOrder)));
        post.Bind(IsVisibleProperty, new Binding(nameof(OilServiceEstimateViewModel.ShowPurchaseOrder)));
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
                Input("PurchaseOrderNumber", "Required PO number", 100),
                Reveal("Add odometer or note", new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        Input("Odometer", "Odometer, whole number (optional)", 10),
                        Input("JobNote", "Service note (optional)", 500)
                    }
                })
            }
        };
        poFields.Bind(IsVisibleProperty, new Binding(nameof(OilServiceEstimateViewModel.ShowPurchaseOrder)));
        poFields.Bind(IsEnabledProperty, new Binding("!IsDraftLocked"));
        var quickCreate = QuickCreate();
        quickCreate.Bind(IsVisibleProperty, new Binding(nameof(OilServiceEstimateViewModel.CanManageCustomers)));
        var findProduct = new ActionButton("Find product", ActionButtonVariant.Secondary);
        var productSearch = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                product,
                Row("*,84,Auto", unit, productCount, Button("Add product", "AddSelectedProductCommand"))
            }
        };
        productSearch.Bind(IsVisibleProperty, new Binding("ShowProductSearch"));
        findProduct.Click += (_, _) =>
        {
            if (DataContext is not OilServiceEstimateViewModel model) return;
            model.ShowProductSearch = true;
            Dispatcher.UIThread.Post(product.Open);
        };
        var draft = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Card("Job details", customer, Row("*,*", vehicle, service), quickCreate),
                Card("Items",
                    Row("*,Auto,Auto", barcode, Button("Add scan", "ScanCommand"), findProduct),
                    productSearch,
                    Reveal("Add customer-supplied material", Row("2*,84,*,Auto",
                        material, materialQuantity, materialUnit, Button("Add material", "AddMaterialCommand"))),
                    DraftRows<OilServiceEstimateProduct>("Products", "RemoveProductCommand", item => $"{item.Name} × {item.Count}"),
                    DraftRows<OilServiceEstimateMaterial>("Materials", "RemoveMaterialCommand",
                        item => $"{item.Description} · {item.Quantity:0.##} {item.Unit} · No charge"))
            }
        };
        draft.Bind(IsEnabledProperty, new Binding("!IsDraftLocked"));
        var estimateControls = new StackPanel
        {
            Spacing = 8,
            Children = { discount, discountFields, Button("Calculate estimate", "PreviewCommand", ActionButtonVariant.Primary) }
        };
        estimateControls.Bind(IsEnabledProperty, new Binding("!IsDraftLocked"));
        var estimate = Card("Estimate", estimateControls, amounts, poFields, post);
        estimate.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRow(estimate, 1);
        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            RowSpacing = 14, ColumnSpacing = 16,
            Children = { draft, estimate }
        };
        var sideBySide = false;
        layout.SizeChanged += (_, args) =>
        {
            var wide = args.NewSize.Width >= 880;
            if (wide == sideBySide) return;
            sideBySide = wide;
            layout.ColumnDefinitions = new ColumnDefinitions(wide ? "3*,2*" : "*");
            layout.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
            Grid.SetRow(estimate, wide ? 0 : 1);
            Grid.SetColumn(estimate, wide ? 1 : 0);
        };
        var scroller = new ScrollViewer
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = layout
        };
        Grid.SetRow(scroller, 1);
        Content = new Grid
        {
            Margin = new Thickness(0, 16, 0, 12),
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 10,
            Children = { status, scroller }
        };
    }

    private static Control QuickCreate()
    {
        var fields = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Row("*,*", Input("NewCustomerName", "New customer name", 200), Input("NewPhone", "Phone number", 50)),
                Row("*,*", Input("NewPlate", "Plate or unit number", 50),
                    Input("NewVehicleDescription", "Vehicle description (optional)", 160)),
                Reveal("Add contact details", new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        Input("NewBillingAddress", "Billing address (optional)", 500),
                        Row("*,*", Input("NewContactPerson", "Contact person (optional)", 160),
                            Input("NewEmail", "Email (optional)", 254))
                    }
                }),
                Row("Auto,Auto", Button("Create customer and vehicle", "CreateCustomerAndVehicleCommand"),
                    Button("Add vehicle to selected account", "CreateVehicleCommand"))
            }
        };
        fields.Bind(IsEnabledProperty, new Binding("!IsCreating"));
        return Reveal("Add customer or vehicle", fields);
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

    private static ItemsControl DraftRows<T>(string items, string removeCommand, Func<T, string> display) where T : class
    {
        var list = new ItemsControl
        {
            ItemTemplate = new FuncDataTemplate<T>((value, _) =>
            {
                var remove = new ActionButton("Remove", ActionButtonVariant.Ghost, ActionButtonSize.Sm);
                remove.Bind(ActionButton.CommandProperty, new Binding($"DataContext.{removeCommand}")
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(OilServiceEstimateView) }
                });
                remove.Bind(ActionButton.CommandParameterProperty, new Binding());
                var label = new TextBlock
                {
                    Text = value is null ? "" : display(value), TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                };
                return Row("*,Auto", label, remove);
            })
        };
        list.Bind(ItemsControl.ItemsSourceProperty, new Binding(items));
        return list;
    }

    private static Control Reveal(string title, Control fields)
    {
        var toggle = new ActionButton(title, ActionButtonVariant.Secondary);
        fields.IsVisible = false;
        toggle.Click += (_, _) => fields.IsVisible = !fields.IsVisible;
        return new StackPanel { Spacing = 6, Children = { toggle, fields } };
    }

    private static Control AmountRow(string label, string path, string format = "₱{0:N2}", bool emphasize = false)
    {
        var amount = new TextBlock { FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        amount.Bind(TextBlock.TextProperty, new Binding(path) { StringFormat = format });
        if (emphasize) amount.Classes.Add("h3");
        return Row("*,Auto", new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }, amount);
    }

    private static TextBlock Muted(string text)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        label.BindResource(TextBlock.ForegroundProperty, "MutedForeground");
        return label;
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
