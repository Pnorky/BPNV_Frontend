using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.Dialogs;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

internal sealed class OilServiceHistoryView : UserControl
{
    public OilServiceHistoryView()
    {
        var search = new TextBox { Classes = { "search" }, PlaceholderText = "Job, customer, plate, or PO", MaxLength = 200 };
        search.Bind(TextBox.TextProperty, TwoWay(nameof(OilServiceHistoryViewModel.Search)));
        var period = new DateRangePicker { PlaceholderText = "All dates", MinWidth = 225 };
        period.Bind(DateRangePicker.StartDateProperty, TwoWay(nameof(OilServiceHistoryViewModel.FromDate)));
        period.Bind(DateRangePicker.EndDateProperty, TwoWay(nameof(OilServiceHistoryViewModel.ToDate)));
        var status = new SelectDropdown { MinWidth = 130 };
        status.Bind(SelectDropdown.ItemsSourceProperty, new Binding(nameof(OilServiceHistoryViewModel.Statuses)));
        status.Bind(SelectDropdown.SelectedItemProperty, TwoWay(nameof(OilServiceHistoryViewModel.SelectedStatus)));
        var load = new ActionButton("Load jobs");
        load.Bind(Button.CommandProperty, new Binding(nameof(OilServiceHistoryViewModel.LoadCommand)));
        var details = new ActionButton("View job", ActionButtonVariant.Secondary);
        details.Click += async (_, _) =>
        {
            if (DataContext is not OilServiceHistoryViewModel model || TopLevel.GetTopLevel(this) is not Window owner ||
                await model.LoadSelectedAsync() is not { } job) return;
            await ShowDetailsAsync(owner, model, job);
        };
        Grid.SetColumn(period, 1);
        Grid.SetColumn(status, 2);
        Grid.SetColumn(load, 3);
        Grid.SetColumn(details, 4);
        var filters = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"),
            ColumnSpacing = 8, Children = { search, period, status, load, details }
        };

        var table = new PagedTable { ItemName = "job", ItemNamePlural = "jobs", IsSelectable = true, MinTableWidth = 1320 };
        table.Bind(PagedTable.ItemsSourceProperty, new Binding(nameof(OilServiceHistoryViewModel.Jobs)));
        table.Bind(PagedTable.SelectedItemProperty, TwoWay(nameof(OilServiceHistoryViewModel.SelectedJob)));
        table.Bind(PagedTable.IsLoadingProperty, new Binding(nameof(OilServiceHistoryViewModel.IsBusy)));
        table.Bind(PagedTable.ErrorMessageProperty, new Binding(nameof(OilServiceHistoryViewModel.ErrorMessage)));
        table.Bind(PagedTable.RetryCommandProperty, new Binding(nameof(OilServiceHistoryViewModel.LoadCommand)));
        table.Bind(PagedTable.PageSizeProperty, TwoWay(nameof(OilServiceHistoryViewModel.PageSize)));
        table.Bind(PagedTable.ExternalPageProperty, new Binding(nameof(OilServiceHistoryViewModel.Page)));
        table.Bind(PagedTable.ExternalTotalCountProperty, new Binding(nameof(OilServiceHistoryViewModel.TotalCount)));
        table.Bind(PagedTable.ExternalPreviousCommandProperty, new Binding(nameof(OilServiceHistoryViewModel.PreviousCommand)));
        table.Bind(PagedTable.ExternalNextCommandProperty, new Binding(nameof(OilServiceHistoryViewModel.NextCommand)));
        table.Columns.Add(TextColumn("JOB", job => job.JobNumber, new GridLength(140)));
        table.Columns.Add(TextColumn("SERVICE", job => job.ServiceDisplay));
        table.Columns.Add(TextColumn("DATE / TIME", job => StoreDateTime.FormatCompactUtc(job.CreatedAtUtc), new GridLength(185)));
        table.Columns.Add(TextColumn("CUSTOMER", job => job.CustomerName));
        table.Columns.Add(TextColumn("PLATE / UNIT", job => job.PlateOrUnitNumber));
        table.Columns.Add(TextColumn("PO NUMBER", job => job.PurchaseOrderNumber));
        table.Columns.Add(CustomerRunningBalancesView.Money<OilServiceJobSummaryResponse>("GROSS", job => job.GrossTotal, false));
        table.Columns.Add(CustomerRunningBalancesView.Money<OilServiceJobSummaryResponse>("DISCOUNT", job => job.Discount, false));
        table.Columns.Add(CustomerRunningBalancesView.Money<OilServiceJobSummaryResponse>("TOTAL", job => job.Total, false));
        table.Columns.Add(PagedTableColumn.CreateStatus<OilServiceJobSummaryResponse>(job => job.StatusDisplay, new GridLength(125)));
        table.Columns.Add(TextColumn("CREATED BY", job => job.CreatedBy));
        Grid.SetRow(table, 1);
        Content = new Grid
        {
            Margin = new Thickness(0, 16, 0, 24), RowDefinitions = new RowDefinitions("Auto,*"),
            RowSpacing = 12, Children = { filters, table }
        };
    }

    private static async Task ShowDetailsAsync(Window owner, OilServiceHistoryViewModel model, OilServiceJobDetailsResponse details)
    {
        var job = details.Job;
        var dialog = new Window
        {
            Title = $"Oil Service job · {job.JobNumber}", Width = 760, Height = 660,
            MinWidth = 600, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dialog.BindResource(BackgroundProperty, "Background");
        dialog.BindResource(ForegroundProperty, "Foreground");
        var content = new StackPanel { Margin = new Thickness(24), Spacing = 10 };
        content.Children.Add(new TextBlock { Classes = { "h2" }, Text = $"{job.JobNumber} · {job.ServiceDisplay}" });
        content.Children.Add(Text($"{job.CustomerName} · {job.AccountNumber} · {job.PlateOrUnitNumber} {details.VehicleDescription}".Trim()));
        content.Children.Add(Text($"PO: {job.PurchaseOrderNumber} · Account charge: {details.ChargeNumber}"));
        content.Children.Add(new StatusBadge { Status = job.StatusDisplay });
        content.Children.Add(Text($"Pricing: {job.PricingDisplay}"));
        content.Children.Add(Text($"Gross ₱{job.GrossTotal:N2} · Discount ₱{job.Discount:N2} · Net ₱{job.Total:N2}"));
        content.Children.Add(Text($"Recorded by {job.CreatedBy} · {StoreDateTime.FormatUtc(job.CreatedAtUtc)}"));
        if (details.Odometer is { } odometer) content.Children.Add(Text($"Odometer: {odometer:N0}"));
        if (details.Note is { } note) content.Children.Add(Text($"Service note: {note}"));
        if (details.AppliedDiscount is { } discount) content.Children.Add(Text($"Discount reason: {discount.Reason}"));
        if (details.VoidReason is { } voidReason) content.Children.Add(Text($"Void reason: {voidReason}"));
        content.Children.Add(new TextBlock { Classes = { "h3" }, Text = "Service and products" });
        foreach (var line in details.Lines)
            content.Children.Add(Text($"{line.Particular} · {line.Quantity:0.###} {line.Unit} × ₱{line.UnitPrice:N2}" +
                $" · Discount ₱{line.DiscountAmount:N2} · Net ₱{line.NetAmount:N2}"));
        if (details.Materials.Count > 0)
        {
            content.Children.Add(new TextBlock { Classes = { "h3" }, Text = "Customer-supplied materials" });
            foreach (var material in details.Materials)
                content.Children.Add(Text($"{material.Description} · {material.Quantity:0.##} {material.Unit} · No charge"));
        }
        if (details.CanVoid)
        {
            var reason = new TextBox { PlaceholderText = "Required void reason", MaxLength = 500, Classes = { "form-input" } };
            var error = Text("");
            var voidButton = new ActionButton("Void unpaid PO job", ActionButtonVariant.Danger);
            voidButton.Click += async (_, _) =>
            {
                var value = reason.Text?.Trim();
                if (string.IsNullOrEmpty(value)) { error.Text = "Enter a void reason."; return; }
                var confirm = new ConfirmDialog();
                confirm.SetConfirmation("Void this PO job?", "This removes the outstanding charge and restores the linked stock.", "Void job");
                await confirm.ShowDialog(dialog);
                if (!confirm.Confirmed) return;
                voidButton.IsEnabled = false;
                try
                {
                    await model.VoidAsync(job.Id, value);
                    dialog.Close();
                    await model.LoadCommand.ExecuteAsync(null);
                }
                catch (Exception exception) when (OilServiceHistoryViewModel.IsApiFailure(exception))
                {
                    error.Text = UserFacingErrors.Get(exception, "The PO job could not be voided.");
                }
                finally { voidButton.IsEnabled = true; }
            };
            content.Children.Add(reason);
            content.Children.Add(error);
            content.Children.Add(voidButton);
        }
        else if (job.Status == ApiCustomerAccountChargeStatus.Posted)
        {
            var blocked = Text("This job cannot be voided because a payment has been applied to its account charge.");
            blocked.BindResource(TextBlock.ForegroundProperty, "MutedForeground");
            content.Children.Add(blocked);
        }
        var close = new ActionButton("Close", ActionButtonVariant.Secondary);
        close.Click += (_, _) => dialog.Close();
        content.Children.Add(close);
        dialog.Content = new ScrollViewer { Content = content };
        await dialog.ShowDialog(owner);
    }

    private static PagedTableColumn TextColumn(string name, Func<OilServiceJobSummaryResponse, string> value, GridLength? width = null) =>
        PagedTableColumn.Create(name, value, width, isSortable: false);

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    private static Binding TwoWay(string path) => new(path) { Mode = BindingMode.TwoWay };
}
