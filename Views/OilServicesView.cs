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
    private const string OwnSuppliesRate = "Oil change labor — Customer brings supplies";
    private const string StoreProductsRate = "Oil change labor — Uses store products";
    private const string DialysisRate = "Transmission dialysis fee";

    public OilServicesView()
    {
        var save = new ActionButton("Save rates", ActionButtonVariant.Primary);
        save.Bind(IsEnabledProperty, new Binding(nameof(OilServicesViewModel.CanSaveRates)));
        save.Click += async (_, _) =>
        {
            if (DataContext is not OilServicesViewModel viewModel || TopLevel.GetTopLevel(this) is not Window owner ||
                !viewModel.TryPrepareSave(out var request)) return;

            var dialog = new ConfirmDialog();
            dialog.SetConfirmation("Save rates?",
                "New jobs will use these rates. Completed jobs keep their original prices.", "Save rates");
            await dialog.ShowDialog(owner);
            if (dialog.Confirmed) await viewModel.SaveAsync(request);
        };

        var reload = new ActionButton("Reload rates", ActionButtonVariant.Secondary);
        reload.Bind(Button.CommandProperty, new Binding(nameof(OilServicesViewModel.LoadCommand)));
        reload.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.CanReloadRates)));

        var discard = new ActionButton("Discard changes", ActionButtonVariant.Secondary);
        discard.Bind(Button.CommandProperty, new Binding(nameof(OilServicesViewModel.DiscardRatesCommand)));
        discard.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.CanSaveRates)));

        var editor = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                RateField(OwnSuppliesRate, nameof(OilServicesViewModel.CustomerSuppliedLaborPrice)),
                RateField(StoreProductsRate, nameof(OilServicesViewModel.StoreProductLaborPrice)),
                RateField(DialysisRate, nameof(OilServicesViewModel.TransmissionDialysisPrice))
            }
        };
        editor.Bind(IsEnabledProperty, new Binding(nameof(OilServicesViewModel.CanEditRates)));

        var rateCard = Card(new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Classes = { "h2" }, Text = "Service rates" },
                Text("Enter amounts in pesos. Changes apply to future jobs."),
                editor,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, discard, reload } }
            }
        });
        var previewCard = PricingPreview();
        Grid.SetRow(previewCard, 1);
        var cards = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            RowSpacing = 16,
            ColumnSpacing = 16,
            Children = { rateCard, previewCard }
        };
        var sideBySide = false;
        cards.SizeChanged += (_, args) =>
        {
            var wide = args.NewSize.Width >= 860;
            if (sideBySide == wide) return;

            sideBySide = wide;
            cards.ColumnDefinitions = new ColumnDefinitions(wide ? "3*,2*" : "*");
            cards.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
            Grid.SetColumn(previewCard, wide ? 1 : 0);
            Grid.SetRow(previewCard, wide ? 0 : 1);
        };

        var savedStatus = Text("");
        savedStatus.FontWeight = FontWeight.SemiBold;
        savedStatus.Bind(TextBlock.TextProperty, new Binding(nameof(OilServicesViewModel.SavedRateStatus)));
        var status = Muted("");
        status.Bind(TextBlock.TextProperty, new Binding(nameof(OilServicesViewModel.StatusMessage)));
        status.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.HasRateMessage)));
        var saving = new Loader { Width = 48, VerticalAlignment = VerticalAlignment.Center };
        saving.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.IsSavingRates)));
        Grid.SetColumn(saving, 1);

        var statusBanner = new Border
        {
            Padding = new Thickness(16, 12),
            CornerRadius = new CornerRadius(7),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ColumnSpacing = 12,
                Children = { new StackPanel { Spacing = 4, Children = { savedStatus, status } }, saving }
            }
        };
        statusBanner.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Secondary"));
        var settings = new ScrollViewer
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel
            {
                Margin = new Thickness(0, 16, 0, 24), Spacing = 16,
                Children = { statusBanner, cards }
            }
        };
        var estimate = new OilServiceEstimateView();
        estimate.Bind(DataContextProperty, new Binding(nameof(OilServicesViewModel.Estimate)));
        var history = new OilServiceHistoryView();
        history.Bind(DataContextProperty, new Binding(nameof(OilServicesViewModel.History)));
        var historyTab = new TabItem { Header = "History", Content = history };
        var tabs = new TabControl
        {
            Margin = new Thickness(30, 12, 30, 0),
            Items =
            {
                new TabItem { Header = "Rates", Content = settings },
                new TabItem { Header = "New Job", Content = estimate },
                historyTab
            }
        };
        tabs.SelectionChanged += (_, args) =>
        {
            if (!ReferenceEquals(args.Source, tabs) || DataContext is not OilServicesViewModel viewModel) return;
            if (ReferenceEquals(tabs.SelectedItem, historyTab) && !viewModel.History.IsBusy)
                viewModel.History.LoadCommand.Execute(null);
        };
        Content = tabs;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is OilServicesViewModel { CanManageServices: false } cashier)
                Content = new OilServiceEstimateView { DataContext = cashier.Estimate, Margin = new Thickness(30, 12, 30, 0) };
            else
                Content = tabs;
        };
    }

    private static Border PricingPreview()
    {
        var unsavedText = new TextBlock { Text = "Unsaved", FontWeight = FontWeight.SemiBold };
        unsavedText.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("AccentForeground"));
        var unsaved = new Border
        {
            Padding = new Thickness(8, 4),
            CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = unsavedText
        };
        unsaved.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Accent"));
        unsaved.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.HasUnsavedRates)));
        Grid.SetColumn(unsaved, 1);

        var amounts = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                PreviewRow(OwnSuppliesRate, nameof(OilServicesViewModel.CustomerSuppliedPreview)),
                PreviewRow(StoreProductsRate, nameof(OilServicesViewModel.StoreProductPreview)),
                PreviewRow(DialysisRate, nameof(OilServicesViewModel.DialysisPreview))
            }
        };
        amounts.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.ShowPricingPreview)));
        return Card(new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    ColumnSpacing = 8,
                    Children = { new TextBlock { Classes = { "h2" }, Text = "Rate preview" }, unsaved }
                },
                amounts,
                Muted("Transmission dialysis includes oil-change labor. Store products cost extra.")
            }
        });
    }

    private static Border PreviewRow(string label, string path)
    {
        var amount = Text("");
        amount.FontWeight = FontWeight.SemiBold;
        amount.VerticalAlignment = VerticalAlignment.Center;
        amount.TextAlignment = TextAlignment.Right;
        amount.Bind(TextBlock.TextProperty, new Binding(path));
        Grid.SetColumn(amount, 1);

        var row = new Border
        {
            Padding = new Thickness(12, 10),
            CornerRadius = new CornerRadius(7),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ColumnSpacing = 12,
                Children = { Text(label), amount }
            }
        };
        row.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Secondary"));
        return row;
    }

    private static Border Card(Control content)
    {
        var card = new Border
        {
            Classes = { "theme-card" },
            Padding = new Thickness(20),
            VerticalAlignment = VerticalAlignment.Top,
            Child = content
        };
        card.Bind(Border.BackgroundProperty, new DynamicResourceExtension("Card"));
        return card;
    }

    private static Control RateField(string label, string path)
    {
        var field = new NumberField { Minimum = 0, Maximum = OilServicesViewModel.MaximumRate, FormatString = "0.00" };
        field.Bind(NumberField.ValueProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        field.Bind(IsVisibleProperty, new Binding($"!{nameof(OilServicesViewModel.IsLoadingRates)}"));
        Avalonia.Automation.AutomationProperties.SetName(field, $"{label} (pesos)");
        var skeleton = new SkeletonBox { Height = 42, CornerRadius = new CornerRadius(7) };
        skeleton.Bind(IsVisibleProperty, new Binding(nameof(OilServicesViewModel.IsLoadingRates)));
        return new StackPanel { Spacing = 4, Children = { Text(label), new Grid { Children = { field, skeleton } } } };
    }

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Muted(string text)
    {
        var label = Text(text);
        label.Bind(TextBlock.ForegroundProperty, new DynamicResourceExtension("MutedForeground"));
        return label;
    }
}
