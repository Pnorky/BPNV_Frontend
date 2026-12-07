using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.Dialogs;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views;

public sealed class OilServicesView : UserControl
{
    public OilServicesView()
    {
        var save = new ActionButton("Save rates", ActionButtonVariant.Primary);
        save.Bind(IsEnabledProperty, new Binding(nameof(OilServicesViewModel.CanEditRates)));
        save.Click += async (_, _) =>
        {
            if (DataContext is not OilServicesViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner ||
                !viewModel.TryPrepareSave(out var request)) return;

            var dialog = new ConfirmDialog();
            dialog.SetConfirmation("Save Oil Service rates?",
                "These rates apply to future jobs. Completed jobs keep their original prices.", "Save rates");
            await dialog.ShowDialog(owner);
            if (dialog.Confirmed) await viewModel.SaveAsync(request);
        };

        var reload = new ActionButton("Reload saved rates", ActionButtonVariant.Secondary);
        reload.Bind(Button.CommandProperty, new Binding(nameof(OilServicesViewModel.LoadCommand)));
        reload.Bind(IsEnabledProperty, new Binding("!IsBusy"));

        var editor = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                RateField("Change Oil labor · customer-supplied materials", nameof(OilServicesViewModel.CustomerSuppliedLaborPrice)),
                RateField("Change Oil labor · store products used", nameof(OilServicesViewModel.StoreProductLaborPrice)),
                RateField("Transmission Dialysis fee · includes Change Oil labor", nameof(OilServicesViewModel.TransmissionDialysisPrice))
            }
        };
        editor.Bind(IsEnabledProperty, new Binding(nameof(OilServicesViewModel.CanEditRates)));

        var version = Text("");
        version.Bind(TextBlock.TextProperty, new Binding(nameof(OilServicesViewModel.VersionDisplay)));
        version.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.VersionDisplay))
        {
            Converter = Avalonia.Data.Converters.StringConverters.IsNotNullOrEmpty
        });
        var status = Text("");
        status.VerticalAlignment = VerticalAlignment.Center;
        status.Bind(TextBlock.TextProperty, new Binding(nameof(OilServicesViewModel.StatusMessage)));

        var saving = new Loader { Width = 48, VerticalAlignment = VerticalAlignment.Center };
        saving.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.IsSavingRates)));
        Grid.SetColumn(saving, 1);

        var card = new Border
        {
            Classes = { "theme-card" },
            Padding = new Thickness(20),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Classes = { "h2" }, Text = "Service rates" },
                    Text("Set the labor rates in Philippine pesos. Changes apply only to future service jobs."),
                    version,
                    editor,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, reload } }
                }
            }
        };
        card.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Card"));
        var statusBanner = new Border
        {
            Padding = new Thickness(12, 8),
            Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12, Children = { status, saving } }
        };
        statusBanner.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Secondary"));
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(30), Spacing = 14, MaxWidth = 720,
                HorizontalAlignment = HorizontalAlignment.Left,
                Children = { statusBanner, card }
            }
        };
    }

    private static Control RateField(string label, string path)
    {
        var field = new NumberField { Minimum = 0, Maximum = OilServicesViewModel.MaximumRate, FormatString = "0.00" };
        field.Bind(NumberField.ValueProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        field.Bind(IsVisibleProperty, new Binding($"!{nameof(OilServicesViewModel.IsLoadingRates)}"));
        Avalonia.Automation.AutomationProperties.SetName(field, label);
        var skeleton = new SkeletonBox { Height = 42, CornerRadius = new CornerRadius(7) };
        skeleton.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.IsLoadingRates)));
        return new StackPanel { Spacing = 4, Children = { Text(label), new Grid { Children = { field, skeleton } } } };
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
}
