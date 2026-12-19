using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

public sealed class StatementOfAccountView : UserControl
{
    public StatementOfAccountView(bool showRunningBalances = false)
    {
        if (showRunningBalances)
        {
            var balances = new CustomerRunningBalancesView();
            balances.Bind(DataContextProperty, new Binding($"DataContext.{nameof(StatementOfAccountViewModel.RunningBalances)}") { Source = this });
            Content = balances;
            return;
        }

        var customer = new SearchableSelect { PlaceholderText = "Select customer", SearchTextSelector = item => (item as CustomerResponse)?.SearchText ?? "" };
        customer.Bind(SearchableSelect.ItemsSourceProperty, new Binding("Customers")); customer.Bind(SearchableSelect.SelectedItemProperty, new Binding("SelectedCustomer") { Mode = BindingMode.TwoWay });
        var period = new DateRangePicker
        {
            PlaceholderText = "Select statement period",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        period.Bind(DateRangePicker.StartDateProperty, new Binding("FromDate") { Mode = BindingMode.TwoWay });
        period.Bind(DateRangePicker.EndDateProperty, new Binding("ToDate") { Mode = BindingMode.TwoWay });
        var preview = new ActionButton("Preview SOA", ActionButtonVariant.Primary); preview.Bind(Button.CommandProperty, new Binding("PreviewCommand"));
        var export = new ActionButton("Export PDF", ActionButtonVariant.Secondary); export.Bind(Button.CommandProperty, new Binding("ExportPdfCommand")); export.Bind(IsEnabledProperty, new Binding("HasStatement"));
        var customerField = Field("Customer", customer, 0);
        var periodField = Field("Statement period", period, 1);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Spacing = 12,
            Children = { preview, export }
        };
        Grid.SetColumnSpan(actions, 2);
        Grid.SetRow(actions, 1);
        var filterGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,2.25*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            RowSpacing = 8,
            ColumnSpacing = 12,
            Children = { customerField, periodField, actions }
        };
        var wideFilters = false;
        filterGrid.SizeChanged += (_, args) =>
        {
            var wide = args.NewSize.Width >= 850;
            if (wideFilters == wide) return;

            wideFilters = wide;
            filterGrid.ColumnDefinitions = new ColumnDefinitions(wide ? "*,1.5*,Auto" : "*,2.25*");
            filterGrid.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
            Grid.SetColumnSpan(actions, wide ? 1 : 2);
            Grid.SetColumn(actions, wide ? 2 : 0);
            Grid.SetRow(actions, wide ? 0 : 1);
        };
        var filters = Card(filterGrid);

        var table = new PagedTable { ItemName = "charge line", ItemNamePlural = "charge lines", PageSize = 10, MinTableWidth = 1150 };
        table.Bind(PagedTable.ItemsSourceProperty, new Binding("Statement.Charges"));
        table.Bind(PagedTable.IsLoadingProperty, new Binding(nameof(StatementOfAccountViewModel.IsBusy)));
        table.Columns.Add(PagedTableColumn.Create<CustomerStatementLineResponse, string>("DATE", item => StoreDateTime.ToStoreTimeFromUtc(item.ChargedAtUtc).ToString("MMMM d, yyyy"), Star(1.4)));
        table.Columns.Add(PagedTableColumn.Create<CustomerStatementLineResponse, string>("PARTICULAR", item => item.Particular, Star(1.8)));
        table.Columns.Add(PagedTableColumn.Create<CustomerStatementLineResponse, string>("INVOICE / REF", item => item.InvoiceOrReference, Star(1.4)));
        table.Columns.Add(PagedTableColumn.Create<CustomerStatementLineResponse, string>("PLATE / UNIT", item => item.PlateOrUnitNumber ?? "-", Star(1.3)));
        table.Columns.Add(Money("QUANTITY", item => item.Quantity.ToString("N2"), 1));
        table.Columns.Add(PagedTableColumn.Create<CustomerStatementLineResponse, string>("UNIT", item => item.Unit, Star(0.7)));
        table.Columns.Add(Money("UNIT PRICE", item => item.UnitPrice.ToString("N2"), 1));
        var discount = CustomerRunningBalancesView.Money<CustomerStatementLineResponse>("DISCOUNT", item => item.DiscountAmount);
        discount.Width = Star(1);
        table.Columns.Add(discount);
        table.Columns.Add(Money("NET AMOUNT", item => $"₱{item.NetAmount:N2}", 1.2));
        var tableCard = Card(table); Grid.SetRow(tableCard, 3);
        var status = new TextBlock(); status.Bind(TextBlock.TextProperty, new Binding("StatusMessage")); Grid.SetRow(status, 1);
        var metrics = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*"),
            ColumnSpacing = 10,
            Children =
            {
                Metric("PREVIOUS BALANCE", "PreviousBalanceDisplay", 0),
                Metric("PERIOD DISCOUNTS", "PeriodDiscountsDisplay", 1),
                Metric("NET CURRENT CHARGES", "CurrentChargesDisplay", 2),
                Metric("PERIOD PAYMENTS", "PeriodPaymentsDisplay", 3),
                Metric("TOTAL BALANCE", "TotalBalanceDisplay", 4)
            }
        };
        Grid.SetRow(metrics, 2);
        Content = new Grid
        {
            Margin = new Thickness(30),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            RowSpacing = 14,
            Children = { filters, status, metrics, tableCard }
        };
    }
    private static Border Card(Control child) { var card = new Border { Padding = new Thickness(16), Child = child }; card.Classes.Add("theme-card"); card.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Card")); return card; }
    private static Control Field(string label, Control control, int column) { var panel = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = label, FontSize = 11 }, control } }; Grid.SetColumn(panel, column); return panel; }
    private static Border Metric(string label, string path, int column) { var value = new TextBlock { FontSize = 19, FontWeight = Avalonia.Media.FontWeight.Bold }; value.Bind(TextBlock.TextProperty, new Binding(path)); var card = Card(new StackPanel { Spacing = 3, Children = { new TextBlock { Text = label, FontSize = 10 }, value } }); Grid.SetColumn(card, column); return card; }
    private static PagedTableColumn Money(string header, Func<CustomerStatementLineResponse, string> selector, double width) { var column = PagedTableColumn.Create(header, selector, Star(width)); column.HorizontalAlignment = HorizontalAlignment.Right; return column; }
    private static GridLength Star(double value) => new(value, GridUnitType.Star);
}
