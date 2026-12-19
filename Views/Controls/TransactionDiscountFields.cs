using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;
using AvaloniaApp.Views.UI;

namespace AvaloniaApp.Views.Controls;

internal sealed class TransactionDiscountFields : StackPanel
{
    public TransactionDiscountFields(bool showToggle = true)
    {
        var apply = new CheckBox { Content = "Apply discount" };
        apply.Bind(ToggleButton.IsCheckedProperty, Edit(nameof(TransactionDiscountViewModel.ApplyDiscount)));

        var type = new SelectDropdown
        {
            ItemsSource = Enum.GetValues<ApiOilServiceDiscountType>(),
            ItemTemplate = new FuncDataTemplate<ApiOilServiceDiscountType>((value, _) => new TextBlock
            {
                Text = value == ApiOilServiceDiscountType.Percentage ? "Percentage" : "Fixed peso amount"
            }, false)
        };
        type.Bind(SelectDropdown.SelectedItemProperty, Edit(nameof(TransactionDiscountViewModel.Type)));
        AutomationProperties.SetName(type, "Discount type");

        var value = new NumberField { Minimum = 0, Maximum = TransactionDiscountViewModel.MaximumValue, FormatString = "0.###" };
        value.Bind(NumberField.ValueProperty, Edit(nameof(TransactionDiscountViewModel.Value)));
        AutomationProperties.SetName(value, "Discount value");
        Grid.SetColumn(value, 1);

        var reason = new TextBox { PlaceholderText = "Required discount reason", MaxLength = 500 };
        reason.Classes.Add("form-input");
        reason.Bind(TextBox.TextProperty, Edit(nameof(TransactionDiscountViewModel.Reason)));
        AutomationProperties.SetName(reason, "Discount reason");

        var details = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, Children = { type, value } },
                reason
            }
        };
        details.Bind(IsVisibleProperty, new Binding(nameof(TransactionDiscountViewModel.ApplyDiscount)));
        Spacing = 6;
        if (showToggle) Children.Add(apply);
        Children.Add(details);
        Bind(DataContextProperty, new Binding("Discount"));
    }

    private static Binding Edit(string property) => new(property) { Mode = BindingMode.TwoWay };
}
