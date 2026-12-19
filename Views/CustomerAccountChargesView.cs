using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.Controls;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

public sealed class CustomerAccountChargesView : UserControl
{
    private const double ChargeControlHeight = 42;

    public CustomerAccountChargesView()
    {
        var statusText = BoundText("StatusMessage");
        statusText.TextWrapping = TextWrapping.Wrap;
        statusText.VerticalAlignment = VerticalAlignment.Center;
        var viewSavedCharge = new ActionButton("View in History", ActionButtonVariant.Secondary, ActionButtonSize.Sm);
        Bind(viewSavedCharge, IsVisibleProperty, "HasSavedCharge");
        Bind(viewSavedCharge, IsEnabledProperty, "!IsBusy");
        var status = Resource(new Border
        {
            Padding = new Thickness(12, 9), CornerRadius = new CornerRadius(7),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12,
                Children = { statusText, At(viewSavedCharge, 1) }
            }
        }, Border.BackgroundProperty, "Secondary");

        var customer = new SearchableSelect
        {
            PlaceholderText = "Select customer account",
            SearchTextSelector = item => (item as CustomerResponse)?.SearchText ?? ""
        };
        Bind(customer, SearchableSelect.ItemsSourceProperty, "Customers");
        Bind(customer, SearchableSelect.SelectedItemProperty, "SelectedCustomer");
        var vehicle = new SearchableSelect { PlaceholderText = "Optional plate or unit" };
        Bind(vehicle, SearchableSelect.ItemsSourceProperty, "Vehicles");
        Bind(vehicle, SearchableSelect.SelectedItemProperty, "SelectedVehicle");
        var date = new ShadcnDateTimePicker { ShowTime = false, DateLabel = "CHARGE DATE", ShowDateLabel = false };
        Bind(date, ShadcnDateTimePicker.SelectedDateProperty, "ChargeDate");
        var reference = Input("InvoiceReference", "Use the charge number if left blank", 100);
        var note = Input("Note", "Add a note for this charge", 500);
        Avalonia.Automation.AutomationProperties.SetName(reference, "External reference");
        Avalonia.Automation.AutomationProperties.SetName(note, "Charge note");
        var optionalFields = new Grid
        {
            IsVisible = false,
            ColumnDefinitions = new ColumnDefinitions("*,1.5*"),
            ColumnSpacing = 12,
            Children = { Field("EXTERNAL REFERENCE", reference), At(Field("NOTE", note), 1) }
        };
        var detailsToggle = new ActionButton("Show optional details", ActionButtonVariant.Ghost, ActionButtonSize.Sm, "ChevronDown")
        {
            HorizontalAlignment = HorizontalAlignment.Left
        };
        detailsToggle.Click += (_, _) =>
        {
            optionalFields.IsVisible = !optionalFields.IsVisible;
            detailsToggle.Text = optionalFields.IsVisible ? "Hide optional details" : "Show optional details";
            detailsToggle.Icon = optionalFields.IsVisible ? "ChevronUp" : "ChevronDown";
        };
        var moreDetails = new StackPanel
        {
            Spacing = 6,
            Children = { detailsToggle, optionalFields }
        };
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,*,*"), ColumnSpacing = 12,
            Children = { Field("CUSTOMER", customer), At(Field("CHARGE DATE", date), 1), At(Field("PLATE / UNIT", vehicle), 2) }
        };

        var scanner = Input("ScannerText", "Scan a product barcode, then press Enter", 64);
        Avalonia.Automation.AutomationProperties.SetName(scanner, "Product barcode");
        scanner.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.Key != Key.Enter || scanner.DataContext is not CustomerAccountChargesViewModel viewModel) return;
            viewModel.ScanBarcodeCommand.Execute(null);
            eventArgs.Handled = true;
        };
        var scanButton = Button("Add scan", "ScanBarcodeCommand", true);
        scanButton.Click += (_, _) => scanner.Focus();
        var product = new SearchableSelect
        {
            PlaceholderText = "Search product name or SKU",
            Height = ChargeControlHeight,
            SearchTextSelector = item => item is PosProductResponse value
                ? $"{value.Name} {value.Sku} {value.Barcode}" : ""
        };
        Avalonia.Automation.AutomationProperties.SetName(product, "Product name or SKU");
        Bind(product, SearchableSelect.ItemsSourceProperty, "Products");
        Bind(product, SearchableSelect.SelectedItemProperty, "SelectedProduct");
        product.ItemTemplate = new FuncDataTemplate<PosProductResponse>((option, _) => new TextBlock
        {
            Text = option is null ? "" : $"{option.Name} · {option.CatalogDetails}",
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var fuel = new SearchableSelect { PlaceholderText = "Select fuel type" };
        Avalonia.Automation.AutomationProperties.SetName(fuel, "Fuel type");
        Bind(fuel, SearchableSelect.ItemsSourceProperty, "Fuels");
        Bind(fuel, SearchableSelect.SelectedItemProperty, "SelectedFuel");
        fuel.ItemTemplate = new FuncDataTemplate<FuelProductResponse>((option, _) => new TextBlock
        {
            Text = option is null ? "" : $"{option.Name} · {option.CurrentPriceDisplay}",
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var addProduct = Button("Add product", "AddSelectedProductCommand");
        var addFuel = Button("Add fuel", "AddSelectedFuelCommand");
        var liters = Number("FuelLiters", "0.00", 0.01m, 999999999999999.99m, 0.01m);
        Avalonia.Automation.AutomationProperties.SetName(liters, "Liters");
        addProduct.Height = fuel.Height = liters.Height = addFuel.Height = ChargeControlHeight;
        var findProduct = new ActionButton("Find product", ActionButtonVariant.Secondary, "ChevronDown");
        var findFuel = new ActionButton("Add fuel", ActionButtonVariant.Secondary, "ChevronDown");
        var productLabel = Muted("PRODUCT NAME OR SKU");
        productLabel.VerticalAlignment = VerticalAlignment.Center;
        var productPanel = new Grid
        {
            IsVisible = false,
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10,
            Children = { productLabel, At(product, 1), At(addProduct, 2) }
        };
        var fuelLabel = Muted("FUEL TYPE");
        var litersLabel = Muted("LITERS");
        fuelLabel.VerticalAlignment = litersLabel.VerticalAlignment = VerticalAlignment.Center;
        var fuelPanel = new Grid
        {
            IsVisible = false,
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,160,Auto"), ColumnSpacing = 10,
            Children = { fuelLabel, At(fuel, 1), At(litersLabel, 2), At(liters, 3), At(addFuel, 4) }
        };
        findProduct.Click += (_, _) => ShowItemPanel(productPanel.IsVisible ? null : productPanel);
        findFuel.Click += (_, _) => ShowItemPanel(fuelPanel.IsVisible ? null : fuelPanel);
        var fallbackButton = new ActionButton("Find product", ActionButtonVariant.Ghost, ActionButtonSize.Sm);
        fallbackButton.Click += (_, _) =>
        {
            ShowItemPanel(productPanel);
            product.Focus();
            if (DataContext is CustomerAccountChargesViewModel model) model.ShowProductSearchFallback = false;
        };
        var fallbackHint = Muted("Barcode not found. Search by product name or SKU.");
        fallbackHint.VerticalAlignment = VerticalAlignment.Center;
        var scanFallback = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { fallbackHint, fallbackButton }
        };
        Bind(scanFallback, IsVisibleProperty, "ShowProductSearchFallback");

        void ShowItemPanel(Control? panel)
        {
            productPanel.IsVisible = panel == productPanel;
            fuelPanel.IsVisible = panel == fuelPanel;
            findProduct.Icon = productPanel.IsVisible ? "ChevronUp" : "ChevronDown";
            findFuel.Icon = fuelPanel.IsVisible ? "ChevronUp" : "ChevronDown";
        }

        var addManual = Button("Add manual line", "AddLineCommand");
        scanner.Height = scanButton.Height = findProduct.Height = findFuel.Height = addManual.Height = ChargeControlHeight;
        Bind(addManual, IsVisibleProperty, "CanManageCharges");
        var tools = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"), ColumnSpacing = 8,
            Children =
            {
                scanner, At(scanButton, 1), At(findProduct, 2), At(findFuel, 3), At(addManual, 4)
            }
        };

        var lines = new ItemsControl();
        Bind(lines, ItemsControl.ItemsSourceProperty, "Lines");
        lines.ItemTemplate = new FuncDataTemplate<CustomerAccountChargeLineViewModel>((_, _) => ChargeLineRow(), true);
        var amountHeader = Muted("AMOUNT");
        amountHeader.HorizontalAlignment = HorizontalAlignment.Right;
        var lineHeader = new Border
        {
            Padding = new Thickness(0, 0, 8, 4),
            Child = ChargeLineGrid(Muted("ITEM"), Muted("QUANTITY"), Muted("UNIT"), Muted("UNIT PRICE"), amountHeader)
        };
        Bind(lineHeader, IsVisibleProperty, "HasLines");
        var lineTable = new StackPanel { Children = { lineHeader, lines } };
        var emptyLines = Muted("No items yet. Scan a product or add fuel.");
        Bind(emptyLines, IsVisibleProperty, "!HasLines");
        var total = BoundText("ChargeTotalDisplay");
        total.FontSize = 28; total.FontWeight = FontWeight.Bold;
        Resource(total, TextBlock.ForegroundProperty, "Primary");
        var save = Button("Save account charge", "SaveCommand", true);
        Bind(save, IsEnabledProperty, "CanSave");
        var discountAction = new ActionButton("Add discount", ActionButtonVariant.Ghost)
        {
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Bind(discountAction, Avalonia.Controls.Button.CommandProperty, "ToggleDiscountEditorCommand");
        Bind(discountAction, ContentControl.ContentProperty, "DiscountActionText");
        Bind(discountAction, IsEnabledProperty, "!IsBusy");
        var discountSummary = BoundText("DiscountSummary");
        discountSummary.TextWrapping = TextWrapping.Wrap;
        Bind(discountSummary, IsVisibleProperty, "ShowDiscountSummary");
        var summary = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 16,
            Children =
            {
                new StackPanel { Spacing = 4, Children = { discountAction, discountSummary } },
                At(new StackPanel { Spacing = 2, Children = { Muted("CHARGE TOTAL"), total } }, 1), At(save, 2)
            }
        };
        var discountEditor = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TransactionDiscountFields(showToggle: false),
                Button("Remove discount", "RemoveDiscountCommand")
            }
        };
        Bind(discountEditor, IsVisibleProperty, "IsEditingDiscount");
        Bind(discountEditor, IsEnabledProperty, "!IsBusy");
        var form = Card(new StackPanel
        {
            Spacing = 12,
            Children = { header, moreDetails, Heading("Charge lines"), tools, scanFallback, productPanel, fuelPanel, emptyLines, lineTable }
        });
        Bind(form, IsEnabledProperty, "!IsBusy");
        var chargeEditor = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8,
            Children =
            {
                new ScrollViewer
                {
                    Content = form,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                },
                At(Card(new StackPanel { Spacing = 10, Children = { summary, discountEditor } }), row: 1)
            }
        };

        var table = new PagedTable
        {
            ItemName = "account charge", ItemNamePlural = "account charges", PageSize = 10,
            IsSelectable = true, MinTableWidth = 1000
        };
        Bind(table, PagedTable.ItemsSourceProperty, "Charges");
        Bind(table, PagedTable.SelectedItemProperty, "SelectedCharge");
        Bind(table, PagedTable.IsLoadingProperty, "IsHistoryLoading");
        Bind(table, PagedTable.ErrorMessageProperty, "HistoryError");
        Bind(table, PagedTable.RetryCommandProperty, "RetryHistoryCommand");
        Bind(table, PagedTable.PageSizeProperty, "HistoryPageSize");
        Bind(table, PagedTable.ExternalPageProperty, "HistoryPage");
        Bind(table, PagedTable.ExternalTotalCountProperty, "HistoryTotalCount");
        Bind(table, PagedTable.ExternalPreviousCommandProperty, "PreviousHistoryCommand");
        Bind(table, PagedTable.ExternalNextCommandProperty, "NextHistoryCommand");
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("CHARGE NO.", item => item.ChargeNumber, Star(1.1)));
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("DATE", item => item.ChargeDateDisplay, Star(1)));
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("CUSTOMER", item => item.CustomerName, Star(1.6)));
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("INVOICE / REF", item => item.InvoiceReference, Star(1.3)));
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("PLATE / UNIT", item => item.PlateOrUnitNumber ?? "-", Star(1.1)));
        var totalColumn = PagedTableColumn.Create<CustomerAccountChargeResponse, decimal>("TOTAL", item => item.Total, Star(1));
        totalColumn.ValueSelector = item => ((CustomerAccountChargeResponse)item).TotalDisplay;
        totalColumn.HorizontalAlignment = HorizontalAlignment.Right;
        table.Columns.Add(totalColumn);
        table.Columns.Add(PagedTableColumn.CreateStatus<CustomerAccountChargeResponse>(item => item.StatusDisplay, new GridLength(110)));
        table.Columns.Add(PagedTableColumn.Create<CustomerAccountChargeResponse, string>("CREATED BY", item => item.CreatedByName, Star(1.1)));

        var voidReason = Input("VoidReason", "Required reason for voiding the selected unallocated charge", 500);
        var voidButton = Button("Void selected charge", "VoidSelectedCommand");
        voidReason.Height = voidButton.Height = ChargeControlHeight;
        voidButton.VerticalAlignment = VerticalAlignment.Bottom;
        Bind(voidButton, IsEnabledProperty, "CanVoid");
        var voidRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12,
            Children = { Field("VOID REASON", voidReason), At(voidButton, 1) }
        };
        Bind(voidRow, IsVisibleProperty, "CanManageCharges");
        var voidHint = Muted("Select an unallocated posted charge to void it.");
        Bind(voidHint, IsVisibleProperty, "CanManageCharges");
        var historyFilterLabel = BoundText("HistoryFilterLabel");
        historyFilterLabel.VerticalAlignment = VerticalAlignment.Center;
        var historyFilter = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { historyFilterLabel, Button("Show all charges", "ClearHistoryFilterCommand") }
        };
        Bind(historyFilter, IsVisibleProperty, "HasHistoryFilter");
        var postedDiscount = BoundText("SelectedCharge.DiscountSummary");
        postedDiscount.TextWrapping = TextWrapping.Wrap;
        var postedLines = new ItemsControl();
        Bind(postedLines, ItemsControl.ItemsSourceProperty, "SelectedCharge.Lines");
        postedLines.ItemTemplate = new FuncDataTemplate<CustomerAccountChargeLineResponse>((_, _) =>
            new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 14,
                Children = { BoundText("Particular"), At(MutedBound("QuantityDisplay"), 1), At(BoundText("LineTotalDisplay"), 2) }
            }, true);
        var postedDetails = new StackPanel
        {
            Spacing = 4,
            Children = { postedDiscount, new ScrollViewer { Content = postedLines, MaxHeight = 120 } }
        };
        var history = Card(new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            RowSpacing = 8,
            Children =
            {
                new StackPanel { Spacing = 8, Children = { historyFilter, voidHint } },
                At(voidRow, row: 1), At(table, row: 2), At(postedDetails, row: 3)
            }
        });

        var historyTab = new TabItem { Header = "History", Content = history };
        var tabs = new TabControl
        {
            Items =
            {
                new TabItem { Header = "New charge", Content = chargeEditor },
                historyTab
            }
        };
        viewSavedCharge.Click += async (_, _) =>
        {
            if (DataContext is not CustomerAccountChargesViewModel model) return;
            tabs.SelectedItem = historyTab;
            await model.ViewSavedChargeAsync();
        };
        Content = new Grid
        {
            Margin = new Thickness(30, 12, 30, 16),
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8,
            Children = { status, At(tabs, row: 1) }
        };
    }

    private static Control ChargeLineRow()
    {
        var remove = Button("Remove", "DataContext.RemoveLineCommand", ancestor: typeof(CustomerAccountChargesView));
        remove.Bind(Avalonia.Controls.Button.CommandParameterProperty, new Binding());
        var quantity = Number("Quantity", "0.00", 0.01m, 999999999999999.99m, 0.01m);
        Bind(quantity, NumberField.FormatStringProperty, "QuantityFormat");
        Bind(quantity, NumberField.MinimumProperty, "QuantityIncrement");
        Bind(quantity, NumberField.IncrementProperty, "QuantityIncrement");
        var amount = BoundText("AmountDisplay"); amount.FontWeight = FontWeight.SemiBold;
        amount.HorizontalAlignment = HorizontalAlignment.Right;
        var particular = Input("Particular", "Enter item description", 200);
        var unit = Input("Unit", "e.g. Job", 30);
        var price = Number("UnitPrice", "0.000", 0, 99999999999999.999m, 0.001m);
        Bind(price, NumberField.FormatStringProperty, "UnitPriceFormat");
        Avalonia.Automation.AutomationProperties.SetName(particular, "Item description");
        Avalonia.Automation.AutomationProperties.SetName(quantity, "Quantity");
        Avalonia.Automation.AutomationProperties.SetName(unit, "Unit");
        Avalonia.Automation.AutomationProperties.SetName(price, "Unit price");
        var linkedName = new StackPanel { Spacing = 3, Children = { BoundText("Particular"), MutedBound("SourceDisplay") } };
        var linkedUnit = BoundText("Unit");
        var linkedPrice = BoundText("UnitPriceDisplay");
        foreach (var editor in new Control[] { particular, unit, price }) Bind(editor, IsVisibleProperty, "IsManual");
        foreach (var label in new Control[] { linkedName, linkedUnit, linkedPrice }) Bind(label, IsVisibleProperty, "IsLinked");
        foreach (var editor in new Control[] { particular, quantity, unit, price, remove }) editor.Height = ChargeControlHeight;
        var row = ChargeLineGrid(new Panel { Children = { linkedName, particular } }, quantity,
            new Panel { Children = { linkedUnit, unit } }, new Panel { Children = { linkedPrice, price } }, amount, remove);
        var highlight = Resource(new Border { IsHitTestVisible = false, CornerRadius = new CornerRadius(6) },
            Border.BackgroundProperty, "Accent");
        Bind(highlight, IsVisibleProperty, "IsRecentlyScanned");
        return Resource(new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 8, 6),
            Child = new Grid { Children = { highlight, row } }
        }, Border.BorderBrushProperty, "Border");
    }

    private static Grid ChargeLineGrid(params Control[] cells)
    {
        var columns = new ColumnDefinitions("3*,1*,0.8*,1.2*,1*,96");
        columns[1].MaxWidth = 128;
        columns[2].MaxWidth = 104;
        columns[3].MaxWidth = 150;
        columns[4].MaxWidth = 138;
        var grid = new Grid { ColumnDefinitions = columns, ColumnSpacing = 10 };
        for (var column = 0; column < cells.Length; column++)
        {
            cells[column].VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(At(cells[column], column));
        }
        return grid;
    }

    private static TextBox Input(string path, string placeholder, int maxLength = 0)
    {
        var value = new TextBox { PlaceholderText = placeholder, MaxLength = maxLength, Classes = { "form-input" } };
        Bind(value, TextBox.TextProperty, path); return value;
    }
    private static NumberField Number(string path, string format, decimal minimum, decimal maximum, decimal increment)
    {
        var value = new NumberField { Minimum = minimum, Maximum = maximum, FormatString = format, Increment = increment };
        Bind(value, NumberField.ValueProperty, path); return value;
    }
    private static ActionButton Button(string text, string command, bool primary = false, Type? ancestor = null)
    {
        var value = new ActionButton(text, primary ? ActionButtonVariant.Primary : ActionButtonVariant.Secondary);
        value.Bind(Avalonia.Controls.Button.CommandProperty, ancestor is null ? new Binding(command) : new Binding(command)
        { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = ancestor } });
        return value;
    }
    private static StackPanel Field(string label, Control control) => new() { Spacing = 4, Children = { Muted(label), control } };
    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 18, FontWeight = FontWeight.SemiBold };
    private static TextBlock Muted(string text) => Resource(new TextBlock { Text = text, FontSize = 11, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, "MutedForeground");
    private static TextBlock BoundText(string path) { var value = new TextBlock(); Bind(value, TextBlock.TextProperty, path); return value; }
    private static TextBlock MutedBound(string path) { var value = BoundText(path); value.FontSize = 11; return Resource(value, TextBlock.ForegroundProperty, "MutedForeground"); }
    private static Border Card(Control child) { var value = new Border { Padding = new Thickness(20), Child = child, HorizontalAlignment = HorizontalAlignment.Stretch }; value.Classes.Add("theme-card"); return Resource(value, Border.BackgroundProperty, "Card"); }
    private static T At<T>(T control, int column = 0, int row = 0, int span = 1) where T : Control { Grid.SetColumn(control, column); Grid.SetRow(control, row); Grid.SetColumnSpan(control, span); return control; }
    private static T Bind<T>(T target, AvaloniaProperty property, string path) where T : AvaloniaObject { target.Bind(property, new Binding(path)); return target; }
    private static T Resource<T>(T target, AvaloniaProperty property, string key) where T : AvaloniaObject { target.Bind(property, new DynamicResourceExtension(key)); return target; }
    private static GridLength Star(double value) => new(value, GridUnitType.Star);
}
