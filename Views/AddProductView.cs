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
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

public class AddProductView : UserControl
{
    public AddProductView()
    {
        var content = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(0, 0, 18, 0),
            Children =
            {
                Status(),
                Card(SupplierSection(), new Thickness(20)),
                Card(ProductDetails(), new Thickness(20)),
                Card(ReorderSection(), new Thickness(20)),
                Card(PackageSection(), new Thickness(20))
            }
        };
        Content = new ScrollViewer
        {
            Content = content,
            Margin = new Thickness(30, 30, 12, 30),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }

    private static Control ProductDetails()
    {
        var itemType = new SearchableSelect { PlaceholderText = "Select item type" };
        Bind(itemType, SearchableSelect.ItemsSourceProperty, "ItemTypes");
        Bind(itemType, SearchableSelect.SelectedItemProperty, "ItemType");

        var barcode = At(Field("PIECE BARCODE", InputBox("PieceBarcode", "Required for Merchandise; optional otherwise")), column: 2);
        Grid.SetColumnSpan(barcode, 2);

        var primary = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.2*,1.2*,1.2*,1.2*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 12,
            Children =
            {
                Field("ITEM TYPE", itemType),
                At(SkuField(), column: 1),
                barcode,
                At(Field("PRODUCT NAME", InputBox("Name", "Required")), row: 1),
                At(CategoryField(), column: 1, row: 1),
                At(Field("BASE UNIT LABEL", InputBox("Unit", "piece")), column: 2, row: 1),
                At(Field("PURCHASE PRICE / PIECE", Number("CostPrice", "0.00")), column: 3, row: 1),
                At(Field("SELLING PRICE", Number("RegularPrice", "0.00")), row: 2),
                At(Field("EMPLOYEE PRICE (0 = SELLING)", Number("EmployeePrice", "0.00")), column: 1, row: 2),
                At(SalesReportCategoryField(), column: 2, row: 2),
                At(ProductFlags(), row: 3)
            }
        };
        Grid.SetColumnSpan(primary.Children[^1], 4);

        return new StackPanel { Spacing = 16, Children = { Heading("Required product details"), primary } };
    }

    private static Control ProductFlags()
    {
        var sellable = new SelectionCheckbox("Available for sale");
        sellable.Bind(ToggleButton.IsCheckedProperty, new Binding("IsSellable") { Mode = BindingMode.TwoWay });
        sellable.Bind(InputElement.IsEnabledProperty, new Binding("CanChooseSellable"));
        var perishable = new SelectionCheckbox("Track expiry dates");
        perishable.Bind(ToggleButton.IsCheckedProperty, new Binding("IsPerishable") { Mode = BindingMode.TwoWay });
        var hint = Muted("Choose this for products customers can buy. Track expiry dates for food and drinks that can spoil.");
        hint.VerticalAlignment = VerticalAlignment.Center;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 20,
            Children = { sellable, perishable, hint }
        };
    }

    private static Control ReorderSection()
    {
        var fields = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*,*"),
            ColumnSpacing = 12,
            Children =
            {
                Field("CRITICAL LEVEL", Number("CriticalReorderLevel", "0")),
                At(Field("ORDER QTY AT CRITICAL", Number("CriticalOrderQuantity", "0", 1)), column: 1),
                At(Field("WARNING LEVEL", Number("WarningReorderLevel", "0", 1)), column: 2),
                At(Field("ORDER QTY AT WARNING", Number("WarningOrderQuantity", "0", 1)), column: 3)
            }
        };
        return new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Heading("Two-level reorder rules"),
                Muted("Total stock is checked against the lower critical level first, then the higher warning level. Each level uses its own fixed order quantity."),
                fields
            }
        };
    }

    private static Control SkuField()
    {
        var input = InputBox("Sku", "Auto-generated, editable");
        var regenerate = Button("Regenerate", "GenerateSkuFromProductCommand");
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 6,
            Children = { input, At(regenerate, column: 1) }
        };
        return Field("SKU (AUTO-GENERATED)", row);
    }

    private static Control CategoryField()
    {
        var category = new SearchableSelect { PlaceholderText = "Select or type a category", AllowCustomValue = true };
        Bind(category, SearchableSelect.ItemsSourceProperty, "Categories");
        Bind(category, SearchableSelect.SelectedItemProperty, "Category");
        return Field("CATEGORY", SkeletonBox.Field(category, nameof(AddProductViewModel.IsLoadingCategories)));
    }

    private static Control SalesReportCategoryField()
    {
        var category = new SearchableSelect { PlaceholderText = "Select report category" };
        Bind(category, SearchableSelect.ItemsSourceProperty, "SalesReportCategories");
        Bind(category, SearchableSelect.SelectedItemProperty, "SalesReportCategory");
        return Field("SALES REPORT CATEGORY", SkeletonBox.Field(category, nameof(AddProductViewModel.IsLoadingCategories)));
    }

    private static Control PackageSection()
    {
        var add = Button("Add package", "AddPackageCommand");
        Grid.SetColumn(add, 1);
        var heading = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children =
            {
                new StackPanel { Children = { Heading("Package units"), Muted("Suggested package prices start from the current base prices and remain editable.") } },
                add
            }
        };

        var packages = new ItemsControl();
        Bind(packages, ItemsControl.ItemsSourceProperty, "Packages");
        packages.ItemTemplate = new FuncDataTemplate<ProductPackageDraft>((_, _) => PackageRow(), true);
        return new StackPanel { Spacing = 14, Children = { heading, packages } };
    }

    private static Control PackageRow()
    {
        var remove = new ActionButton("Remove", ActionButtonVariant.Ghost, ActionButtonSize.Sm);
        remove.Bind(Avalonia.Controls.Button.CommandProperty, new Binding("DataContext.RemovePackageCommand")
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(AddProductView) }
        });
        remove.Bind(Avalonia.Controls.Button.CommandParameterProperty, new Binding());
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.2*,1*,0.65*,0.8*,0.8*,Auto"),
            ColumnSpacing = 10,
            Children =
            {
                Field("BARCODE", InputBox("Barcode", "Package barcode")),
                At(Field("LABEL", InputBox("Label", "e.g. Case")), column: 1),
                At(Field("PIECES", Number("PiecesPerUnit", "0", 2)), column: 2),
                At(Field("SELLING", Number("RegularPrice", "0.00")), column: 3),
                At(Field("EMPLOYEE", Number("EmployeePrice", "0.00")), column: 4),
                At(remove, column: 5)
            }
        };
        remove.VerticalAlignment = VerticalAlignment.Bottom;
        return Resource(new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 14),
            Child = row
        }, Border.BorderBrushProperty, "Border");
    }

    private static Control SupplierSection()
    {
        var existingSupplier = new SearchableSelect
        {
            PlaceholderText = "Select an existing supplier",
            SearchTextSelector = item => item is SupplierResponse supplier ? $"{supplier.Name} {supplier.ContactPerson} {supplier.Phone}" : item.ToString() ?? ""
        };
        Bind(existingSupplier, SearchableSelect.ItemsSourceProperty, "Suppliers");
        Bind(existingSupplier, SearchableSelect.SelectedItemProperty, "SelectedSupplier");
        existingSupplier.ItemTemplate = new FuncDataTemplate<SupplierResponse>((_, _) => BoundText("Name"), true);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.2*,1.2*,1*,1*,Auto"),
            ColumnSpacing = 12,
            Children =
            {
                Field("EXISTING SUPPLIER", SkeletonBox.Field(existingSupplier, nameof(AddProductViewModel.IsLoadingSuppliers))),
                At(Field("NEW SUPPLIER NAME", InputBox("SupplierName", "Required when creating")), column: 1),
                At(Field("CONTACT", InputBox("SupplierContact", "Optional")), column: 2),
                At(Field("PHONE", InputBox("SupplierPhone", "Optional")), column: 3),
                At(Button("Create and select", "CreateSupplierCommand", true), column: 4)
            }
        };
        grid.Children[^1].VerticalAlignment = VerticalAlignment.Bottom;
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Heading("Supplier"),
                Muted("Select an existing supplier, or enter a new supplier and create it without leaving this page."),
                grid
            }
        };
    }

    private static Border Status()
    {
        var host = new Border { Padding = new Thickness(12, 8), CornerRadius = new CornerRadius(7), Child = BoundText("StatusMessage") };
        return Resource(host, Border.BackgroundProperty, "Secondary");
    }

    private static StackPanel Field(string label, Control control) => new() { Spacing = 5, Children = { Label(label), control } };
    private static TextBlock Label(string text) { var value = new TextBlock { Text = text }; value.Classes.Add("form-label"); return value; }
    private static TextBlock Heading(string text) { var value = new TextBlock { Text = text }; value.Classes.Add("h3"); return value; }
    private static TextBlock Muted(string text) => Resource(new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap }, TextBlock.ForegroundProperty, "MutedForeground");
    private static TextBlock BoundText(string path) { var value = new TextBlock(); Bind(value, TextBlock.TextProperty, path); return value; }
    private static TextBox InputBox(string path, string placeholder) { var value = new TextBox { PlaceholderText = placeholder }; value.Classes.Add("form-input"); Bind(value, TextBox.TextProperty, path); return value; }
    private static NumberField Number(string path, string format, decimal minimum = 0) { var value = new NumberField { Minimum = minimum, Maximum = format.Contains('.') ? decimal.MaxValue : int.MaxValue, FormatString = format, Increment = 1 }; Bind(value, NumberField.ValueProperty, path); return value; }
    private static Button Button(string text, string command, bool primary = false)
    {
        var value = new ActionButton(text, primary ? ActionButtonVariant.Primary : ActionButtonVariant.Secondary);
        value.Bind(Avalonia.Controls.Button.CommandProperty, new Binding(command));
        return value;
    }
    private static Border Card(Control child, Thickness padding) { var value = new Border { Padding = padding, Child = child }; value.Classes.Add("theme-card"); return Resource(value, Border.BackgroundProperty, "Card"); }
    private static T At<T>(T control, int column = 0, int row = 0) where T : Control { Grid.SetColumn(control, column); Grid.SetRow(control, row); return control; }
    private static T Bind<T>(T target, AvaloniaProperty property, string path) where T : AvaloniaObject { target.Bind(property, new Binding(path)); return target; }
    private static T Resource<T>(T target, AvaloniaProperty property, string key) where T : AvaloniaObject { target.Bind(property, new DynamicResourceExtension(key)); return target; }
}
