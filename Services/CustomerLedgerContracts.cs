namespace AvaloniaApp.Services;

public sealed record CustomerRunningBalanceResponse(Guid CustomerId, string AccountNumber, string CustomerName, bool IsActive,
    decimal PreviousBalance, decimal Charges, decimal Payments, decimal ClosingBalance, DateTime? LastChargeAtUtc,
    DateTime? LastPaymentAtUtc, DateTime? FirstActivityAtUtc = null, IReadOnlyList<string>? VehiclesUsed = null);

public sealed record CustomerLedgerLineResponse(string Particular, decimal Quantity, string Unit, decimal UnitPrice,
    decimal NetAmount, decimal DiscountAmount = 0);

public sealed record CustomerLedgerEntryResponse(Guid Id, DateTime EffectiveAtUtc, string Type, string Number,
    string Reference, string? PlateOrUnitNumber, string? PaymentMethod, decimal Charge, decimal Payment,
    decimal RunningBalance, IReadOnlyList<CustomerLedgerLineResponse> Lines);

public sealed record CustomerLedgerPageResponse(CustomerRunningBalanceResponse Summary,
    IReadOnlyList<CustomerLedgerEntryResponse> Items, int Page, int PageSize, int TotalCount);
