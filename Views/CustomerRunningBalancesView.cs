using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

internal sealed class CustomerRunningBalancesView : UserControl
{
    public CustomerRunningBalancesView()
    {
        var search = new TextBox { Classes = { "search" }, PlaceholderText = "Search customer, account number, or plate / unit" };
        search.Bind(TextBox.TextProperty, new Binding(nameof(CustomerRunningBalancesViewModel.Search)));
        var nonzero = new CheckBox { Content = "Hide zero balances" };
        nonzero.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(CustomerRunningBalancesViewModel.NonzeroOnly)) { Mode = BindingMode.TwoWay });
        var load = new ActionButton("Refresh", ActionButtonVariant.Secondary);
        load.Bind(Button.CommandProperty, new Binding(nameof(CustomerRunningBalancesViewModel.LoadCommand)));

        var open = new ActionButton("View ledger", ActionButtonVariant.Secondary);
        open.Bind(IsEnabledProperty, new Binding(nameof(CustomerRunningBalancesViewModel.CanOpenLedger)));
        open.Click += async (_, _) =>
        {
            if (DataContext is CustomerRunningBalancesViewModel viewModel && viewModel.CreateLedger() is { } ledger &&
                TopLevel.GetTopLevel(this) is Window owner)
                await new CustomerLedgerDialog(ledger).ShowDialog(owner);
        };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { nonzero, load, open }
        };
        var filters = new StackPanel { Spacing = 8, Children = { search, actions } };
        Grid.SetRow(filters, 2);

        var table = new PagedTable { ItemName = "customer account", ItemNamePlural = "customer accounts", IsSelectable = true, MinTableWidth = 390 };
        table.Bind(PagedTable.ItemsSourceProperty, new Binding(nameof(CustomerRunningBalancesViewModel.Rows)));
        table.Bind(PagedTable.SelectedItemProperty, new Binding(nameof(CustomerRunningBalancesViewModel.SelectedAccount)) { Mode = BindingMode.TwoWay });
        table.Bind(PagedTable.IsLoadingProperty, new Binding(nameof(CustomerRunningBalancesViewModel.IsBusy)));
        table.Bind(PagedTable.ErrorMessageProperty, new Binding(nameof(CustomerRunningBalancesViewModel.ErrorMessage)));
        table.Bind(PagedTable.RetryCommandProperty, new Binding(nameof(CustomerRunningBalancesViewModel.LoadCommand)));
        table.Bind(PagedTable.IsFilteredProperty, new Binding(nameof(CustomerRunningBalancesViewModel.IsFiltered)));
        table.Bind(PagedTable.ClearFiltersCommandProperty, new Binding(nameof(CustomerRunningBalancesViewModel.ClearFiltersCommand)));
        table.Columns.Add(PagedTableColumn.Create<CustomerRunningBalanceResponse, string>(
            "ACCOUNT", row => row.AccountNumber, new GridLength(140)));
        table.Columns.Add(PagedTableColumn.Create<CustomerRunningBalanceResponse, string>("CUSTOMER", row => row.CustomerName));
        table.Columns.Add(PagedTableColumn.Create<CustomerRunningBalanceResponse, string>("VEHICLES USED",
            row => row.VehiclesUsed is { Count: > 0 } plates ? string.Join(", ", plates) : "—"));
        var balance = Money<CustomerRunningBalanceResponse>("BALANCE", row => row.ClosingBalance);
        balance.Width = new GridLength(135);
        table.Columns.Add(balance);
        Grid.SetRow(table, 3);

        var description = new TextBlock
        {
            Text = "Balances are for the entire account. Select a customer to view their ledger and export a statement.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        description.BindResource(TextBlock.ForegroundProperty, "MutedForeground");
        Grid.SetRow(description, 1);
        Content = new Grid
        {
            Margin = new Thickness(30),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            RowSpacing = 12,
            Children =
            {
                new TextBlock { Classes = { "h2" }, Text = "Customer running balances" },
                description, filters, table
            }
        };
    }

    internal static PagedTableColumn Money<T>(string heading, Func<T, decimal> value, bool sortable = true) where T : class
    {
        var column = PagedTableColumn.Create(heading, value, isSortable: sortable);
        column.ValueSelector = row => $"₱{value((T)row):N2}";
        column.HorizontalAlignment = HorizontalAlignment.Right;
        return column;
    }

}

internal sealed class CustomerLedgerDialog : Window
{
    public CustomerLedgerDialog(CustomerLedgerViewModel viewModel)
    {
        Title = "Customer statement ledger";
        DataContext = viewModel;
        Width = 1160;
        Height = 720;
        MinWidth = 740;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.BindResource(BackgroundProperty, "Background");
        this.BindResource(ForegroundProperty, "Foreground");

        var table = new PagedTable { ItemName = "transaction", ItemNamePlural = "transactions", IsSelectable = true, MinTableWidth = 980 };
        table.Bind(PagedTable.ItemsSourceProperty, new Binding(nameof(CustomerLedgerViewModel.Entries)));
        table.Bind(PagedTable.SelectedItemProperty, new Binding(nameof(CustomerLedgerViewModel.SelectedEntry)) { Mode = BindingMode.TwoWay });
        table.Bind(PagedTable.IsLoadingProperty, new Binding(nameof(CustomerLedgerViewModel.IsBusy)));
        table.Bind(PagedTable.ErrorMessageProperty, new Binding(nameof(CustomerLedgerViewModel.ErrorMessage)));
        table.Bind(PagedTable.RetryCommandProperty, new Binding(nameof(CustomerLedgerViewModel.ReloadCommand)));
        table.Bind(PagedTable.PageSizeProperty, new Binding(nameof(CustomerLedgerViewModel.PageSize)) { Mode = BindingMode.TwoWay });
        table.Bind(PagedTable.ExternalPageProperty, new Binding(nameof(CustomerLedgerViewModel.Page)));
        table.Bind(PagedTable.ExternalTotalCountProperty, new Binding(nameof(CustomerLedgerViewModel.TotalCount)));
        table.Bind(PagedTable.ExternalPreviousCommandProperty, new Binding(nameof(CustomerLedgerViewModel.PreviousCommand)));
        table.Bind(PagedTable.ExternalNextCommandProperty, new Binding(nameof(CustomerLedgerViewModel.NextCommand)));
        table.Columns.Add(PagedTableColumn.Create<CustomerLedgerEntryResponse, string>("DATE / TIME",
            row => StoreDateTime.FormatCompactUtc(row.EffectiveAtUtc), new GridLength(185), isSortable: false));
        var type = PagedTableColumn.Create<CustomerLedgerEntryResponse, string>("TYPE",
            row => row.PaymentMethod is { } method ? $"{row.Type} · {method}" : row.Type, isSortable: false);
        type.WrapText = true;
        table.Columns.Add(type);
        table.Columns.Add(PagedTableColumn.Create<CustomerLedgerEntryResponse, string>("NUMBER", row => row.Number, new GridLength(140), isSortable: false));
        var reference = PagedTableColumn.Create<CustomerLedgerEntryResponse, string>("REFERENCE", row => row.Reference, isSortable: false);
        reference.WrapText = true;
        table.Columns.Add(reference);
        table.Columns.Add(PagedTableColumn.Create<CustomerLedgerEntryResponse, string>("PLATE / UNIT", row => row.PlateOrUnitNumber ?? "—", isSortable: false));
        table.Columns.Add(CustomerRunningBalancesView.Money<CustomerLedgerEntryResponse>("CHARGE", row => row.Charge, false));
        table.Columns.Add(CustomerRunningBalancesView.Money<CustomerLedgerEntryResponse>("PAYMENT", row => row.Payment, false));
        var runningBalance = CustomerRunningBalancesView.Money<CustomerLedgerEntryResponse>("RUNNING BALANCE", row => row.RunningBalance, false);
        runningBalance.Width = new GridLength(150);
        table.Columns.Add(runningBalance);
        Grid.SetRow(table, 3);

        var lines = new PagedTable { ItemName = "charge line", ItemNamePlural = "charge lines", MaxHeight = 205, MinTableWidth = 610 };
        lines.Bind(PagedTable.ItemsSourceProperty, new Binding("SelectedEntry.Lines"));
        lines.Columns.Add(PagedTableColumn.Create<CustomerLedgerLineResponse, string>("PARTICULAR", row => row.Particular, new GridLength(2, GridUnitType.Star)));
        lines.Columns.Add(PagedTableColumn.Create<CustomerLedgerLineResponse, string>("QUANTITY", row => $"{row.Quantity:0.###} {row.Unit}"));
        lines.Columns.Add(CustomerRunningBalancesView.Money<CustomerLedgerLineResponse>("UNIT PRICE", row => row.UnitPrice));
        lines.Columns.Add(CustomerRunningBalancesView.Money<CustomerLedgerLineResponse>("DISCOUNT", row => row.DiscountAmount));
        lines.Columns.Add(CustomerRunningBalancesView.Money<CustomerLedgerLineResponse>("NET AMOUNT", row => row.NetAmount));
        var detail = new StackPanel
        {
            Spacing = 6,
            Children = { new TextBlock { Classes = { "h3" }, Text = "Selected charge lines" }, lines }
        };
        detail.Bind(IsVisibleProperty, new Binding(nameof(CustomerLedgerViewModel.HasChargeLines)));
        Grid.SetRow(detail, 4);

        var period = new DateRangePicker { PlaceholderText = "Select statement period" };
        period.Bind(DateRangePicker.StartDateProperty, new Binding(nameof(CustomerLedgerViewModel.FromDate)) { Mode = BindingMode.TwoWay });
        period.Bind(DateRangePicker.EndDateProperty, new Binding(nameof(CustomerLedgerViewModel.ToDate)) { Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(period, "Statement period");
        var lastMonth = new ActionButton("Last month", ActionButtonVariant.Secondary);
        lastMonth.Bind(Button.CommandProperty, new Binding(nameof(CustomerLedgerViewModel.LastMonthCommand)));
        lastMonth.Bind(IsEnabledProperty, new Binding($"!{nameof(CustomerLedgerViewModel.IsBusy)}"));
        var apply = new ActionButton("Apply period", ActionButtonVariant.Primary);
        apply.Bind(Button.CommandProperty, new Binding(nameof(CustomerLedgerViewModel.ApplyPeriodCommand)));
        apply.Bind(IsEnabledProperty, new Binding(nameof(CustomerLedgerViewModel.CanApplyPeriod)));
        Grid.SetColumn(lastMonth, 1);
        Grid.SetColumn(apply, 2);
        var periodFilter = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Statement period" },
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
                    ColumnSpacing = 8,
                    Children = { period, lastMonth, apply }
                }
            }
        };
        Grid.SetRow(periodFilter, 1);

        var showingPeriod = new TextBlock();
        showingPeriod.Bind(TextBlock.TextProperty, new Binding(nameof(CustomerLedgerViewModel.Period)));
        var metrics = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        metrics.Bind(TextBlock.TextProperty, new Binding(nameof(CustomerLedgerViewModel.TotalsDisplay)));
        var periodSummary = new StackPanel { Spacing = 4, Children = { showingPeriod, metrics } };
        periodSummary.Bind(IsVisibleProperty, new Binding(nameof(CustomerLedgerViewModel.HasLoadedPeriod)));
        Grid.SetRow(periodSummary, 2);

        var exportPdf = new ActionButton("Export SOA PDF", ActionButtonVariant.Secondary);
        var exportExcel = new ActionButton("Export SOA Excel", ActionButtonVariant.Secondary);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { exportPdf, exportExcel } };
        actions.Bind(IsEnabledProperty, new Binding(nameof(CustomerLedgerViewModel.CanExport)));
        Grid.SetColumn(actions, 1);
        exportPdf.Click += async (_, _) => await viewModel.ExportAsync(StorageProvider, "pdf");
        exportExcel.Click += async (_, _) => await viewModel.ExportAsync(StorageProvider, "xlsx");

        Content = new Grid
        {
            Margin = new Thickness(24),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),
            RowSpacing = 12,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    ColumnSpacing = 12,
                    Children =
                    {
                        new TextBlock { Classes = { "h2" }, Text = viewModel.Heading, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                        actions
                    }
                },
                periodFilter, periodSummary, table, detail
            }
        };
        viewModel.ReloadCommand.Execute(null);
    }
}
