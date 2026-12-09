namespace AvaloniaApp.Services;

public enum ApiOilServiceType { ChangeOil, TransmissionDialysis }
public enum ApiOilServicePricingMode { CustomerSupplied, StoreProducts, AdminFreeLabor, DialysisIncludesChangeOil }

public sealed record OilServiceQuoteProductRequest(Guid ProductUnitId, int Count);
public sealed record OilServiceQuoteRequest(Guid CustomerId, Guid CustomerVehicleId, ApiOilServiceType ServiceType,
    IReadOnlyList<OilServiceQuoteProductRequest> Products, CustomerServiceDiscount? Discount);

public sealed record OilServiceQuotedProduct(Guid ProductUnitId, string Product, string Unit, int Count,
    decimal UnitPrice, decimal GrossAmount, decimal DiscountAmount, decimal NetAmount);

public sealed record OilServiceQuoteResponse(ApiOilServicePricingMode PricingMode, decimal ServicePrice, decimal ServiceDiscount,
    decimal ProductSubtotal, decimal GrossTotal, decimal DiscountAmount, decimal Total, bool AllowPurchaseOrders,
    IReadOnlyList<OilServiceQuotedProduct> Products);

public sealed record CreateOilServicePurchaseOrderRequest(Guid IdempotencyKey, OilServiceQuoteRequest Job,
    string PurchaseOrderNumber, uint? Odometer, string? Note, IReadOnlyList<OilServiceMaterialResponse> Materials);
public sealed record OilServiceMaterialResponse(string Description, decimal Quantity, string Unit);
public sealed record OilServiceJobSummaryResponse(Guid Id, string JobNumber, string CustomerName, string AccountNumber,
    string PlateOrUnitNumber, string PurchaseOrderNumber, ApiOilServiceType ServiceType, ApiOilServicePricingMode PricingMode,
    ApiCustomerAccountChargeStatus Status, decimal GrossTotal, decimal Discount, decimal Total, string CreatedBy,
    DateTime CreatedAtUtc)
{
    public string ServiceDisplay => ServiceType == ApiOilServiceType.ChangeOil ? "Change Oil" : "Transmission Dialysis";
    public string StatusDisplay => Status == ApiCustomerAccountChargeStatus.Posted ? "Completed" : "Voided";
    public string PricingDisplay => PricingMode switch
    {
        ApiOilServicePricingMode.CustomerSupplied => "Customer-supplied",
        ApiOilServicePricingMode.StoreProducts => "Store products",
        ApiOilServicePricingMode.AdminFreeLabor => "Free Change Oil labor",
        ApiOilServicePricingMode.DialysisIncludesChangeOil => "Change Oil included",
        _ => "—"
    };
}
public sealed record OilServiceJobLineResponse(string Particular, decimal Quantity, string Unit, decimal UnitPrice,
    decimal GrossAmount, decimal DiscountAmount, decimal NetAmount);
public sealed record OilServiceJobDetailsResponse(OilServiceJobSummaryResponse Job, string ChargeNumber,
    string? VehicleDescription, uint? Odometer, string? Note, CustomerServiceDiscount? AppliedDiscount, bool CanVoid,
    string? VoidReason, IReadOnlyList<OilServiceMaterialResponse> Materials, IReadOnlyList<OilServiceJobLineResponse> Lines);
public sealed record OilServiceJobPageResponse(IReadOnlyList<OilServiceJobSummaryResponse> Items, int Page, int PageSize, int TotalCount);
