using AvaloniaApp.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AvaloniaApp.ViewModels;

public sealed partial class TransactionDiscountViewModel : ObservableObject
{
    public const decimal MaximumValue = 999999999999999.999m;

    [ObservableProperty] private bool _applyDiscount;
    [ObservableProperty] private ApiOilServiceDiscountType _type = ApiOilServiceDiscountType.Percentage;
    [ObservableProperty] private decimal _value;
    [ObservableProperty] private string? _reason;

    public string? Validate(decimal subtotal)
    {
        if (!ApplyDiscount) return null;
        if (Value <= 0 || Value > MaximumValue || decimal.Round(Value, 3) != Value)
            return "Enter a positive discount with up to three decimal places.";
        if (Type == ApiOilServiceDiscountType.Percentage && Value > 100)
            return "A percentage discount cannot exceed 100%.";
        if (Type == ApiOilServiceDiscountType.FixedAmount && Value > subtotal)
            return "The fixed discount cannot exceed the subtotal.";
        if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length > 500)
            return "Enter a discount reason (up to 500 characters).";
        return null;
    }

    public TransactionDiscountRequest? ToRequest() => ApplyDiscount ? new(Type, Value, Reason!.Trim()) : null;

    public decimal Amount(decimal subtotal)
    {
        if (!ApplyDiscount || Validate(subtotal) is not null) return 0;
        return decimal.Round(Type == ApiOilServiceDiscountType.Percentage ? subtotal * Value / 100 : Value,
            2, MidpointRounding.AwayFromZero);
    }

    public void Clear()
    {
        ApplyDiscount = false;
        Type = ApiOilServiceDiscountType.Percentage;
        Value = 0;
        Reason = null;
    }
}
