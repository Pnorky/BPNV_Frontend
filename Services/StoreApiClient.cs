using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaloniaApp.Services;

public sealed class StoreApiClient(AuthApiClient authClient)
{
    public bool IsSuperAdmin => authClient.IsSuperAdmin;
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public Task<IReadOnlyList<UserResponse>> GetUsersAsync(bool includeInactive = true, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<UserResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/users", ("includeInactive", includeInactive ? "true" : "false"))), cancellationToken);

    public Task<UserResponse> CreateUserAsync(CreateUserRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<UserResponse, CreateUserRequest>(HttpMethod.Post, "api/users", request, cancellationToken);

    public Task<UserResponse> UpdateUserAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<UserResponse, UpdateUserRequest>(HttpMethod.Put, $"api/users/{id}", request, cancellationToken);

    public async Task DeactivateUserAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await authClient.SendAuthorizedAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"api/users/{id}"), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var problem = await ReadProblemAsync(response, cancellationToken);
            throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
        }
    }

    public Task<IReadOnlyList<SupplierResponse>> GetSuppliersAsync(
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<SupplierResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/suppliers", ("search", search), ("includeInactive", includeInactive ? "true" : null))),
            cancellationToken);

    public Task<SupplierResponse> CreateSupplierAsync(
        CreateSupplierRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<SupplierResponse, CreateSupplierRequest>(HttpMethod.Post, "api/suppliers", request, cancellationToken);

    public Task<SupplierResponse> UpdateSupplierAsync(Guid id, UpdateSupplierRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<SupplierResponse, UpdateSupplierRequest>(HttpMethod.Put, $"api/suppliers/{id}", request, cancellationToken);

    public async Task DeactivateSupplierAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await authClient.SendAuthorizedAsync(
            () => new HttpRequestMessage(HttpMethod.Delete, $"api/suppliers/{id}"), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var problem = await ReadProblemAsync(response, cancellationToken);
            throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
        }
    }

    public async Task ReactivateSupplierAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await authClient.SendAuthorizedAsync(
            () => new HttpRequestMessage(HttpMethod.Post, $"api/suppliers/{id}/reactivate"), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var problem = await ReadProblemAsync(response, cancellationToken);
            throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
        }
    }

    public Task<IReadOnlyList<EmployeeResponse>> GetEmployeesAsync(
        string? search = null,
        bool includeInactive = false,
        CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<EmployeeResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/employees", ("search", search), ("includeInactive", includeInactive ? "true" : null))),
            cancellationToken);

    public Task<EmployeeResponse> CreateEmployeeAsync(CreateEmployeeRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<EmployeeResponse, CreateEmployeeRequest>(HttpMethod.Post, "api/employees", request, cancellationToken);

    public Task<EmployeeResponse> UpdateEmployeeAsync(Guid id, UpdateEmployeeRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<EmployeeResponse, UpdateEmployeeRequest>(HttpMethod.Put, $"api/employees/{id}", request, cancellationToken);

    public Task<EmployeeResponse> SetEmployeePinAsync(Guid id, SetEmployeePinRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<EmployeeResponse, SetEmployeePinRequest>(HttpMethod.Put, $"api/employees/{id}/pin", request, cancellationToken);

    public Task DeactivateEmployeeAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/employees/{id}", cancellationToken);

    public Task ReactivateEmployeeAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/employees/{id}/reactivate", cancellationToken);

    public Task<IReadOnlyList<ManagedCategoryResponse>> GetManagedCategoriesAsync(
        ApiManagedCategoryKind kind, bool includeInactive = false, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<ManagedCategoryResponse>>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery(
            "api/categories", ("kind", kind.ToString()), ("includeInactive", includeInactive ? "true" : null))), cancellationToken);

    public Task<ManagedCategoryResponse> CreateManagedCategoryAsync(CreateManagedCategoryRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ManagedCategoryResponse, CreateManagedCategoryRequest>(HttpMethod.Post, "api/categories", request, cancellationToken);

    public Task<ManagedCategoryResponse> UpdateManagedCategoryAsync(Guid id, UpdateManagedCategoryRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ManagedCategoryResponse, UpdateManagedCategoryRequest>(HttpMethod.Put, $"api/categories/{id}", request, cancellationToken);

    public Task DeactivateManagedCategoryAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/categories/{id}", cancellationToken);

    public Task ReactivateManagedCategoryAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/categories/{id}/reactivate", cancellationToken);

    public Task<FuelProductPageResponse> GetFuelsAsync(string? search = null,
        bool includeInactive = false, int page = 1, int pageSize = 100, CancellationToken cancellationToken = default) =>
        SendAsync<FuelProductPageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/fuels",
            ("search", search), ("includeInactive", includeInactive ? "true" : null),
            ("page", page.ToString(CultureInfo.InvariantCulture)),
            ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<FuelProductResponse> CreateFuelAsync(
        CreateFuelProductRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<FuelProductResponse, CreateFuelProductRequest>(HttpMethod.Post, "api/fuels", request, cancellationToken);

    public Task<FuelProductResponse> UpdateFuelAsync(Guid id,
        UpdateFuelProductRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<FuelProductResponse, UpdateFuelProductRequest>(HttpMethod.Put, $"api/fuels/{id}", request, cancellationToken);

    public Task DeactivateFuelAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/fuels/{id}", cancellationToken);

    public Task ReactivateFuelAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/fuels/{id}/reactivate", cancellationToken);

    public Task<FuelPricePageResponse> GetFuelPriceHistoryAsync(Guid id, int page = 1, int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        SendAsync<FuelPricePageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery($"api/fuels/{id}/prices",
            ("page", page.ToString(CultureInfo.InvariantCulture)),
            ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<FuelProductResponse> ChangeFuelPriceAsync(Guid id,
        ChangeFuelPriceRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<FuelProductResponse, ChangeFuelPriceRequest>(HttpMethod.Post, $"api/fuels/{id}/prices", request, cancellationToken);

    public Task<EmployeeBalancePageResponse> GetEmployeeBalancesAsync(
        string? search = null, bool includeInactive = true, string sortBy = "employeeName",
        bool sortDescending = false, int page = 1, int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        SendAsync<EmployeeBalancePageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery(
            "api/employee-balances", ("search", search), ("includeInactive", includeInactive ? "true" : "false"),
            ("sortBy", sortBy), ("sortDescending", sortDescending ? "true" : null),
            ("page", page.ToString(CultureInfo.InvariantCulture)), ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<EmployeeBalanceResponse> GetEmployeeBalanceAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        SendAsync<EmployeeBalanceResponse>(() => new HttpRequestMessage(HttpMethod.Get, $"api/employee-balances/{employeeId}"), cancellationToken);

    public Task<IReadOnlyList<EmployeeDebtPaymentResponse>> GetEmployeeDebtPaymentsAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<EmployeeDebtPaymentResponse>>(() => new HttpRequestMessage(HttpMethod.Get, $"api/employee-balances/{employeeId}/payments"), cancellationToken);

    public Task<IReadOnlyList<EmployeeOwedPurchaseResponse>> GetEmployeeOwedPurchasesAsync(Guid employeeId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<EmployeeOwedPurchaseResponse>>(() => new HttpRequestMessage(HttpMethod.Get, $"api/employee-balances/{employeeId}/owed-purchases"), cancellationToken);

    public Task<EmployeeDebtPaymentResponse> CreateEmployeeDebtPaymentAsync(Guid employeeId, CreateEmployeeDebtPaymentRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<EmployeeDebtPaymentResponse, CreateEmployeeDebtPaymentRequest>(HttpMethod.Post, $"api/employee-balances/{employeeId}/payments", request, cancellationToken);

    public Task<OilServiceSettingsResponse> GetOilServiceSettingsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<OilServiceSettingsResponse>(() => new HttpRequestMessage(HttpMethod.Get, "api/oil-services/settings"), cancellationToken);

    public Task<OilServiceSettingsResponse> SaveOilServiceSettingsAsync(SaveOilServiceSettingsRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<OilServiceSettingsResponse, SaveOilServiceSettingsRequest>(
            HttpMethod.Put, "api/oil-services/settings", request, cancellationToken);

    public Task<CustomerPageResponse> GetCustomersAsync(string? search = null, bool includeInactive = false,
        int page = 1, int pageSize = 100, CancellationToken cancellationToken = default, string? plateOrUnit = null) =>
        SendAsync<CustomerPageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/customers",
            ("search", search), ("plateOrUnit", plateOrUnit), ("includeInactive", includeInactive ? "true" : "false"),
            ("page", page.ToString(CultureInfo.InvariantCulture)), ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<NextCustomerAccountNumberResponse> GetNextCustomerAccountNumberAsync(CancellationToken cancellationToken = default) =>
        SendAsync<NextCustomerAccountNumberResponse>(() => new HttpRequestMessage(HttpMethod.Get,
            "api/customers/next-account-number"), cancellationToken);

    public Task<CustomerResponse> CreateCustomerAsync(SaveCustomerRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerResponse, SaveCustomerRequest>(HttpMethod.Post, "api/customers", request, cancellationToken);

    public Task<CustomerResponse> UpdateCustomerAsync(Guid id, SaveCustomerRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerResponse, SaveCustomerRequest>(HttpMethod.Put, $"api/customers/{id}", request, cancellationToken);

    public Task DeactivateCustomerAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/customers/{id}/deactivate", cancellationToken);

    public Task ReactivateCustomerAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/customers/{id}/reactivate", cancellationToken);

    public Task<IReadOnlyList<CustomerVehicleResponse>> GetCustomerVehiclesAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CustomerVehicleResponse>>(() => new HttpRequestMessage(HttpMethod.Get, $"api/customers/{customerId}/vehicles"), cancellationToken);

    public Task<CustomerVehicleResponse> CreateCustomerVehicleAsync(Guid customerId, SaveCustomerVehicleRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerVehicleResponse, SaveCustomerVehicleRequest>(HttpMethod.Post, $"api/customers/{customerId}/vehicles", request, cancellationToken);

    public Task<CustomerVehicleResponse> UpdateCustomerVehicleAsync(Guid customerId, Guid vehicleId,
        SaveCustomerVehicleRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerVehicleResponse, SaveCustomerVehicleRequest>(HttpMethod.Put,
            $"api/customers/{customerId}/vehicles/{vehicleId}", request, cancellationToken);

    public Task DeactivateCustomerVehicleAsync(Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/customers/{customerId}/vehicles/{vehicleId}/deactivate", cancellationToken);

    public Task ReactivateCustomerVehicleAsync(Guid customerId, Guid vehicleId, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/customers/{customerId}/vehicles/{vehicleId}/reactivate", cancellationToken);

    public Task<CustomerAccountChargePageResponse> GetCustomerAccountChargesAsync(Guid? customerId = null,
        DateOnly? fromDate = null, DateOnly? toDate = null, ApiCustomerAccountChargeStatus? status = null,
        string? search = null, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerAccountChargePageResponse>(() => new HttpRequestMessage(HttpMethod.Get,
            WithQuery("api/customer-account-charges", ("customerId", customerId?.ToString()),
                ("fromDate", Date(fromDate)), ("toDate", Date(toDate)), ("status", status?.ToString()),
                ("search", search), ("page", page.ToString(CultureInfo.InvariantCulture)),
                ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<CustomerAccountChargeResponse> GetCustomerAccountChargeAsync(Guid chargeId,
        CancellationToken cancellationToken = default) =>
        SendAsync<CustomerAccountChargeResponse>(() => new HttpRequestMessage(HttpMethod.Get,
            $"api/customer-account-charges/{chargeId}"), cancellationToken);

    public Task<CustomerAccountChargeResponse> CreateCustomerAccountChargeAsync(Guid customerId,
        CreateCustomerAccountChargeRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerAccountChargeResponse, CreateCustomerAccountChargeRequest>(HttpMethod.Post,
            $"api/customers/{customerId}/account-charges", request, cancellationToken);

    public Task<CustomerAccountChargeResponse> VoidCustomerAccountChargeAsync(Guid chargeId,
        VoidCustomerAccountChargeRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerAccountChargeResponse, VoidCustomerAccountChargeRequest>(HttpMethod.Post,
            $"api/customer-account-charges/{chargeId}/void", request, cancellationToken);

    public Task<IReadOnlyList<CustomerPaymentResponse>> GetCustomerPaymentsAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CustomerPaymentResponse>>(() => new HttpRequestMessage(HttpMethod.Get, $"api/customers/{customerId}/payments"), cancellationToken);

    public Task<CustomerPaymentResponse> CreateCustomerPaymentAsync(Guid customerId, CreateCustomerPaymentRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CustomerPaymentResponse, CreateCustomerPaymentRequest>(HttpMethod.Post, $"api/customers/{customerId}/payments", request, cancellationToken);

    public Task<CustomerStatementResponse> GetCustomerStatementAsync(Guid customerId, DateOnly fromDate, DateOnly toDate, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerStatementResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery($"api/customers/{customerId}/statement",
            ("fromDate", fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ("toDate", toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<IReadOnlyList<CustomerRunningBalanceResponse>> GetRunningBalancesAsync(CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CustomerRunningBalanceResponse>>(() =>
            new HttpRequestMessage(HttpMethod.Get, "api/customer-statements/running-balances"), cancellationToken);

    public Task<OilServiceQuoteResponse> QuoteOilServiceAsync(OilServiceQuoteRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<OilServiceQuoteResponse, OilServiceQuoteRequest>(HttpMethod.Post, "api/oil-services/quote", request,
            cancellationToken);

    public Task<OilServiceJobDetailsResponse> CreateOilServicePurchaseOrderAsync(CreateOilServicePurchaseOrderRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<OilServiceJobDetailsResponse, CreateOilServicePurchaseOrderRequest>(HttpMethod.Post,
            "api/oil-services/jobs", request, cancellationToken);

    public Task<OilServiceJobPageResponse> GetOilServiceJobsAsync(string? search, DateOnly? from, DateOnly? to,
        ApiCustomerAccountChargeStatus? status, int page, int pageSize, CancellationToken cancellationToken = default) =>
        SendAsync<OilServiceJobPageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/oil-services/jobs",
            ("search", search), ("fromDate", Date(from)), ("toDate", Date(to)), ("status", status?.ToString()),
            ("page", page.ToString(CultureInfo.InvariantCulture)), ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))),
            cancellationToken);

    public Task<OilServiceJobDetailsResponse> GetOilServiceJobAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<OilServiceJobDetailsResponse>(() => new HttpRequestMessage(HttpMethod.Get, $"api/oil-services/jobs/{id}"),
            cancellationToken);

    public Task<OilServiceJobDetailsResponse> VoidOilServiceJobAsync(Guid id, string reason, CancellationToken cancellationToken = default) =>
        SendJsonAsync<OilServiceJobDetailsResponse, VoidCustomerAccountChargeRequest>(HttpMethod.Post,
            $"api/oil-services/jobs/{id}/void", new(reason), cancellationToken);

    public Task<CustomerLedgerPageResponse> GetCustomerLedgerAsync(Guid customerId, DateOnly fromDate, DateOnly toDate,
        int page, int pageSize, CancellationToken cancellationToken = default) =>
        SendAsync<CustomerLedgerPageResponse>(() => new HttpRequestMessage(HttpMethod.Get,
            WithQuery($"api/customers/{customerId}/statement-ledger",
                ("fromDate", fromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("toDate", toDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("page", page.ToString(CultureInfo.InvariantCulture)),
                ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<ProductResponse> CreateProductAsync(
        CreateProductRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<ProductResponse, CreateProductRequest>(HttpMethod.Post, "api/products", request, cancellationToken);

    public Task<ProductResponse> UpdateProductAsync(
        Guid id,
        UpdateProductRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<ProductResponse, UpdateProductRequest>(HttpMethod.Put, $"api/products/{id}", request, cancellationToken);

    public Task DeactivateProductAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/products/{id}/deactivate", cancellationToken);

    public Task ReactivateProductAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/products/{id}/reactivate", cancellationToken);

    public Task<PagedResponse<ProductResponse>> GetProductsAsync(
        string? search = null,
        ApiInventoryItemType? itemType = null,
        Guid? supplierId = null,
        bool? sellable = null,
        bool includeInactive = false,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<ProductResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/products",
                ("search", search),
                ("itemType", itemType?.ToString()),
                ("supplierId", supplierId?.ToString()),
                ("sellable", sellable?.ToString().ToLowerInvariant()),
                ("includeInactive", includeInactive ? "true" : null),
                ("page", page.ToString()),
                ("pageSize", pageSize.ToString()))),
            cancellationToken);

    public Task<PagedResponse<PosProductResponse>> GetPosProductsAsync(
        string? search = null,
        int page = 1,
        int pageSize = 100,
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<PosProductResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/products/pos",
                ("search", search),
                ("page", page.ToString()),
                ("pageSize", pageSize.ToString()))),
            cancellationToken);

    public Task<PosProductResponse> GetProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default) =>
        SendAsync<PosProductResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, $"api/products/by-barcode/{Uri.EscapeDataString(barcode.Trim())}"),
            cancellationToken);

    public Task<PosProductResponse> GetProductForReceivingByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default) =>
        SendAsync<PosProductResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, $"api/products/receiving/by-barcode/{Uri.EscapeDataString(barcode.Trim())}"),
            cancellationToken);

    public Task<BarcodeLabelDataResponse> GenerateProductBarcodeAsync(
        Guid productId, Guid unitId, CancellationToken cancellationToken = default) =>
        SendAsync<BarcodeLabelDataResponse>(
            () => new HttpRequestMessage(HttpMethod.Post, $"api/products/{productId}/units/{unitId}/barcode/generate"), cancellationToken);

    public Task<BarcodeLabelDataResponse> ReplaceProductBarcodeAsync(
        Guid productId, Guid unitId, CancellationToken cancellationToken = default) =>
        SendJsonAsync<BarcodeLabelDataResponse, ReplaceBarcodeRequest>(
            HttpMethod.Post, $"api/products/{productId}/units/{unitId}/barcode/replace", new ReplaceBarcodeRequest(true), cancellationToken);

    public Task<BarcodeLabelDataResponse> GetProductLabelDataAsync(
        Guid productId, Guid unitId, CancellationToken cancellationToken = default) =>
        SendAsync<BarcodeLabelDataResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, $"api/products/{productId}/units/{unitId}/label-data"), cancellationToken);

    public Task<StockReceiptResponse> ReceiveStockAsync(
        ReceiveStockRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<StockReceiptResponse, ReceiveStockRequest>(HttpMethod.Post, "api/stock-receipts", request, cancellationToken);

    public Task<BatchReceiptValidationResponse> ValidateBatchReceiptAsync(
        BatchReceiptRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<BatchReceiptValidationResponse, BatchReceiptRequest>(
            HttpMethod.Post, "api/stock-receipts/batch/validate", request, cancellationToken);

    public Task<BatchReceiptResponse> ReceiveBatchAsync(
        BatchReceiptRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<BatchReceiptResponse, BatchReceiptRequest>(
            HttpMethod.Post, "api/stock-receipts/batch", request, cancellationToken);

    public Task<PagedResponse<DeliveryHistoryItemResponse>> GetDeliveryHistoryAsync(
        string? receiptNumber = null,
        Guid? supplierId = null,
        Guid? receivedByUserId = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtcExclusive = null,
        int page = 1,
        int pageSize = 20,
        string sortBy = "deliveryAt",
        string sortDirection = "desc",
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<DeliveryHistoryItemResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/stock-receipts/batches",
                ("receiptNumber", receiptNumber),
                ("supplierId", supplierId?.ToString()),
                ("receivedByUserId", receivedByUserId?.ToString()),
                ("fromUtc", fromUtc?.ToString("O")),
                ("toUtcExclusive", toUtcExclusive?.ToString("O")),
                ("sortBy", sortBy),
                ("sortDirection", sortDirection),
                ("page", page.ToString()),
                ("pageSize", pageSize.ToString()))),
            cancellationToken);

    public Task<DeliveryHistoryDetailResponse> GetDeliveryHistoryDetailAsync(
        Guid batchId,
        CancellationToken cancellationToken = default) =>
        SendAsync<DeliveryHistoryDetailResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, $"api/stock-receipts/batches/{batchId}"),
            cancellationToken);

    public Task<StockTransferResponse> TransferToDisplayAsync(
        TransferStockRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<StockTransferResponse, TransferStockRequest>(HttpMethod.Post, "api/stock-transfers", request, cancellationToken);

    public Task<StockCountResponse> RecordStockCountAsync(
        RecordStockCountRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<StockCountResponse, RecordStockCountRequest>(HttpMethod.Post, "api/stock-counts", request, cancellationToken);

    public Task<PagedResponse<StockMovementResponse>> GetStockMovementsAsync(
        string? search = null,
        string? movementType = null,
        string? reference = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtcExclusive = null,
        int page = 1,
        int pageSize = 20,
        string sortBy = "occurredAt",
        string sortDirection = "desc",
        CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<StockMovementResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/stock-movements",
                ("search", search),
                ("movementType", movementType),
                ("reference", reference),
                ("fromUtc", fromUtc?.ToString("O")),
                ("toUtcExclusive", toUtcExclusive?.ToString("O")),
                ("sortBy", sortBy),
                ("sortDirection", sortDirection),
                ("page", page.ToString()),
                ("pageSize", pageSize.ToString()))),
            cancellationToken);

    public Task<IReadOnlyList<InventoryLotBalanceResponse>> GetInventoryLotsAsync(
        Guid productId,
        ApiInventoryStockLocation? location = null,
        bool includeExpired = false,
        CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<InventoryLotBalanceResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/stock-movements/lots",
                ("productId", productId.ToString()),
                ("location", location?.ToString()),
                ("includeExpired", includeExpired ? "true" : "false"))),
            cancellationToken);

    public Task<SpoilageResponse> RecordSpoilageAsync(
        RecordSpoilageRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<SpoilageResponse, RecordSpoilageRequest>(
            HttpMethod.Post, "api/stock-movements/spoilage", request, cancellationToken);

    public Task<SaleResponse> CreateSaleAsync(
        CreateSaleRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<SaleResponse, CreateSaleRequest>(HttpMethod.Post, "api/sales", request, cancellationToken);

    public Task<IReadOnlyList<ShiftDefinitionResponse>> GetShiftDefinitionsAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<ShiftDefinitionResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/cashier-shifts/definitions", ("includeInactive", includeInactive ? "true" : "false"))), cancellationToken);

    public Task<ShiftDefinitionResponse> CreateShiftDefinitionAsync(CreateShiftDefinitionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ShiftDefinitionResponse, CreateShiftDefinitionRequest>(HttpMethod.Post, "api/cashier-shifts/definitions", request, cancellationToken);

    public Task<ShiftDefinitionResponse> UpdateShiftDefinitionAsync(Guid id, UpdateShiftDefinitionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ShiftDefinitionResponse, UpdateShiftDefinitionRequest>(HttpMethod.Put, $"api/cashier-shifts/definitions/{id}", request, cancellationToken);

    public Task DeactivateShiftDefinitionAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/cashier-shifts/definitions/{id}", cancellationToken);

    public Task ReactivateShiftDefinitionAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/cashier-shifts/definitions/{id}/reactivate", cancellationToken);

    public Task<IReadOnlyList<CashierShiftScheduleResponse>> GetCashierShiftSchedulesAsync(
        DateOnly? fromDate = null, DateOnly? toDateExclusive = null, Guid? cashierUserId = null,
        Guid? shiftDefinitionId = null, bool includeInactive = false, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CashierShiftScheduleResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/cashier-shifts/schedules",
                ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)),
                ("cashierUserId", cashierUserId?.ToString()), ("shiftDefinitionId", shiftDefinitionId?.ToString()),
                ("includeInactive", includeInactive ? "true" : "false"))), cancellationToken);

    public Task<CashierShiftScheduleResponse> CreateCashierShiftScheduleAsync(CreateCashierShiftScheduleRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftScheduleResponse, CreateCashierShiftScheduleRequest>(HttpMethod.Post, "api/cashier-shifts/schedules", request, cancellationToken);

    public Task<CashierShiftScheduleResponse> UpdateCashierShiftScheduleAsync(Guid id, UpdateCashierShiftScheduleRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftScheduleResponse, UpdateCashierShiftScheduleRequest>(HttpMethod.Put, $"api/cashier-shifts/schedules/{id}", request, cancellationToken);

    public Task DeactivateCashierShiftScheduleAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/cashier-shifts/schedules/{id}", cancellationToken);

    public Task ReactivateCashierShiftScheduleAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/cashier-shifts/schedules/{id}/reactivate", cancellationToken);

    public Task<IReadOnlyList<CashierShiftOverrideResponse>> GetCashierShiftOverridesAsync(DateOnly fromDate, DateOnly toDateExclusive, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CashierShiftOverrideResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/cashier-shifts/assignment-overrides",
                ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)))), cancellationToken);

    public Task<IReadOnlyList<ResolvedCashierShiftAssignmentResponse>> GetResolvedCashierScheduleAsync(DateOnly fromDate, DateOnly toDateExclusive, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<ResolvedCashierShiftAssignmentResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/cashier-shifts/resolved-schedule",
                ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)))), cancellationToken);

    public Task<CashierShiftOverrideResponse> CreateCashierShiftOverrideAsync(CreateCashierShiftOverrideRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftOverrideResponse, CreateCashierShiftOverrideRequest>(HttpMethod.Post, "api/cashier-shifts/assignment-overrides", request, cancellationToken);

    public Task<CashierShiftOverrideResponse> UpdateCashierShiftOverrideAsync(Guid id, UpdateCashierShiftOverrideRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftOverrideResponse, UpdateCashierShiftOverrideRequest>(HttpMethod.Put, $"api/cashier-shifts/assignment-overrides/{id}", request, cancellationToken);

    public Task DeleteCashierShiftOverrideAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Delete, $"api/cashier-shifts/assignment-overrides/{id}", cancellationToken);

    public Task<CashierClockStatusResponse> GetCashierClockStatusAsync(CancellationToken cancellationToken = default) =>
        SendAsync<CashierClockStatusResponse>(() => new HttpRequestMessage(HttpMethod.Get, "api/cashier-shifts/clock-status"), cancellationToken);

    public Task<CashierShiftSessionResponse> ClockInAsync(ClockInRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftSessionResponse, ClockInRequest>(HttpMethod.Post, "api/cashier-shifts/clock-in", request, cancellationToken);

    public Task<CashierShiftSessionResponse> EmergencySelfOpenAsync(EmergencySelfOpenRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftSessionResponse, EmergencySelfOpenRequest>(HttpMethod.Post, "api/cashier-shifts/emergency-self-open", request, cancellationToken);

    public Task<CashierShiftSessionResponse> ClockOutAsync(ClockOutRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftSessionResponse, ClockOutRequest>(HttpMethod.Post, "api/cashier-shifts/clock-out", request, cancellationToken);

    public Task<PagedResponse<CashierShiftSessionResponse>> GetCashierShiftSessionsAsync(
        DateOnly? fromDate = null, DateOnly? toDateExclusive = null, Guid? cashierUserId = null,
        Guid? shiftDefinitionId = null, ApiCashierShiftSessionStatus? status = null, ApiCashierShiftSessionOrigin? origin = null,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<CashierShiftSessionResponse>>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/cashier-shifts/sessions",
                ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)),
                ("cashierUserId", cashierUserId?.ToString()), ("shiftDefinitionId", shiftDefinitionId?.ToString()),
                ("status", status?.ToString()), ("origin", origin?.ToString()), ("page", page.ToString(CultureInfo.InvariantCulture)),
                ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task<CashierShiftSessionDetailResponse> GetCashierShiftSessionAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendAsync<CashierShiftSessionDetailResponse>(() => new HttpRequestMessage(HttpMethod.Get, $"api/cashier-shifts/sessions/{id}"), cancellationToken);

    public Task<CashierShiftSessionResponse> AdministrativeClockOutAsync(Guid sessionId, AdministrativeClockOutRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftSessionResponse, AdministrativeClockOutRequest>(HttpMethod.Post, $"api/cashier-shifts/sessions/{sessionId}/administrative-clock-out", request, cancellationToken);

    public Task<CashierShiftSessionResponse> RecordRemittanceAsync(Guid sessionId, RecordRemittanceRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftSessionResponse, RecordRemittanceRequest>(HttpMethod.Post, $"api/cashier-shifts/sessions/{sessionId}/remittance", request, cancellationToken);

    public Task<CashierShiftCorrectionResponse> CorrectShiftRemittanceAsync(Guid sessionId, CorrectShiftRemittanceRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftCorrectionResponse, CorrectShiftRemittanceRequest>(HttpMethod.Post, $"api/cashier-shifts/sessions/{sessionId}/corrections", request, cancellationToken);

    public Task<IReadOnlyList<CashierCashAdjustmentResponse>> GetCashAdjustmentsAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<CashierCashAdjustmentResponse>>(() => new HttpRequestMessage(HttpMethod.Get, $"api/cashier-shifts/sessions/{sessionId}/cash-adjustments"), cancellationToken);

    public Task<CashierCashAdjustmentResponse> CreateCashAdjustmentAsync(Guid sessionId, CreateCashAdjustmentRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierCashAdjustmentResponse, CreateCashAdjustmentRequest>(HttpMethod.Post, $"api/cashier-shifts/sessions/{sessionId}/cash-adjustments", request, cancellationToken);

    public Task<CashierCashAdjustmentResponse> ApproveCashAdjustmentAsync(Guid adjustmentId, CashAdjustmentReviewRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierCashAdjustmentResponse, CashAdjustmentReviewRequest>(HttpMethod.Post, $"api/cashier-shifts/cash-adjustments/{adjustmentId}/approve", request, cancellationToken);

    public Task<CashierCashAdjustmentResponse> RejectCashAdjustmentAsync(Guid adjustmentId, CashAdjustmentReviewRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierCashAdjustmentResponse, CashAdjustmentReviewRequest>(HttpMethod.Post, $"api/cashier-shifts/cash-adjustments/{adjustmentId}/reject", request, cancellationToken);

    public Task<CashierShiftCorrectionResponse> CorrectCashAdjustmentAsync(Guid adjustmentId, CorrectCashAdjustmentRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CashierShiftCorrectionResponse, CorrectCashAdjustmentRequest>(HttpMethod.Post, $"api/cashier-shifts/cash-adjustments/{adjustmentId}/corrections", request, cancellationToken);

    public Task<AdminNotificationPageResponse> GetAdminNotificationsAsync(bool unreadOnly = false, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default) =>
        SendAsync<AdminNotificationPageResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/admin-notifications",
            ("unreadOnly", unreadOnly ? "true" : "false"), ("page", page.ToString(CultureInfo.InvariantCulture)),
            ("pageSize", pageSize.ToString(CultureInfo.InvariantCulture)))), cancellationToken);

    public Task MarkAdminNotificationReadAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, $"api/admin-notifications/{id}/read", cancellationToken);

    public Task MarkAllAdminNotificationsReadAsync(CancellationToken cancellationToken = default) =>
        SendWithoutResponseAsync(HttpMethod.Post, "api/admin-notifications/read-all", cancellationToken);

    public Task<CashierShiftReportResponse> GetCashierShiftReportAsync(
        DateOnly fromDate, DateOnly toDateExclusive, Guid? cashierUserId = null,
        Guid? shiftDefinitionId = null, ApiCashierShiftSessionOrigin? origin = null, CancellationToken cancellationToken = default) =>
        SendAsync<CashierShiftReportResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery("api/reports/cashier-shifts",
            ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)),
            ("cashierUserId", cashierUserId?.ToString()), ("shiftDefinitionId", shiftDefinitionId?.ToString()),
            ("origin", origin?.ToString()))), cancellationToken);

    public Task<SalesAccountabilityReportResponse> GetSalesAccountabilityReportAsync(
        DateOnly fromDate, DateOnly toDateExclusive, Guid? cashierUserId = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<SalesAccountabilityReportResponse>(() => new HttpRequestMessage(HttpMethod.Get,
            WithQuery("api/reports/sales-accountability",
                ("fromDate", Date(fromDate)), ("toDateExclusive", Date(toDateExclusive)),
                ("cashierUserId", cashierUserId?.ToString()))), cancellationToken);

    public Task<DashboardResponse> GetDashboardAsync(CancellationToken cancellationToken = default) =>
        SendAsync<DashboardResponse>(() => new HttpRequestMessage(HttpMethod.Get, "api/dashboard"), cancellationToken);

    public Task<SalesReportResponse> GetSalesReportAsync(
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtcExclusive = null,
        ApiCustomerType? customerType = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<SalesReportResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/reports/sales",
                ("fromUtc", fromUtc?.ToString("O")),
                ("toUtcExclusive", toUtcExclusive?.ToString("O")),
                ("customerType", customerType?.ToString()))),
             cancellationToken);

    public Task<SalesReportResponse> GetMySalesReportAsync(
        DateTimeOffset? fromUtc = null, DateTimeOffset? toUtcExclusive = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<SalesReportResponse>(() => new HttpRequestMessage(HttpMethod.Get, WithQuery(
            "api/reports/my-sales",
            ("fromUtc", fromUtc?.ToString("O")),
            ("toUtcExclusive", toUtcExclusive?.ToString("O")))), cancellationToken);

    public Task<InventoryReportResponse> GetInventoryReportAsync(CancellationToken cancellationToken = default) =>
        SendAsync<InventoryReportResponse>(() => new HttpRequestMessage(HttpMethod.Get, "api/reports/inventory"), cancellationToken);

    public Task<OrderReportResponse> GetOrderReportAsync(CancellationToken cancellationToken = default) =>
        SendAsync<OrderReportResponse>(() => new HttpRequestMessage(HttpMethod.Get, "api/reports/orders"), cancellationToken);

    public Task<EmployeePurchaseReportResponse> GetEmployeePurchaseReportAsync(
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtcExclusive = null,
        Guid? employeeId = null,
        CancellationToken cancellationToken = default) =>
        SendAsync<EmployeePurchaseReportResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, WithQuery(
                "api/reports/employee-purchases",
                ("fromUtc", fromUtc?.ToString("O")),
                ("toUtcExclusive", toUtcExclusive?.ToString("O")),
                ("employeeId", employeeId?.ToString()))),
            cancellationToken);

    public Task<InventoryImportValidationResult> ValidateInventoryImportAsync(
        InventoryImportRequest request,
        CancellationToken cancellationToken = default) =>
        SendJsonAsync<InventoryImportValidationResult, InventoryImportRequest>(
            HttpMethod.Post, "api/inventory-imports/validate", request, cancellationToken);

    public async Task<InventoryImportCommitResult> ImportInventoryAsync(
        InventoryImportRequest request,
        CancellationToken cancellationToken = default)
    {
        using var response = await authClient.SendAuthorizedAsync(
            () => new HttpRequestMessage(HttpMethod.Post, "api/inventory-imports")
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            },
            cancellationToken);
        if (response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.Conflict)
            return await response.Content.ReadFromJsonAsync<InventoryImportCommitResult>(JsonOptions, cancellationToken)
                ?? throw new ApiClientException(response.StatusCode, "The API returned an empty response.");

        var problem = await ReadProblemAsync(response, cancellationToken);
        throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
    }

    private Task<TResponse> SendJsonAsync<TResponse, TRequest>(
        HttpMethod method,
        string uri,
        TRequest body,
        CancellationToken cancellationToken) =>
        SendAsync<TResponse>(
            () => new HttpRequestMessage(method, uri)
            {
                Content = JsonContent.Create(body, options: JsonOptions)
            },
            cancellationToken);

    private async Task SendWithoutResponseAsync(
        HttpMethod method,
        string uri,
        CancellationToken cancellationToken)
    {
        using var response = await authClient.SendAuthorizedAsync(
            () => new HttpRequestMessage(method, uri), cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var problem = await ReadProblemAsync(response, cancellationToken);
            throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
        }
    }

    private async Task<T> SendAsync<T>(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        using var response = await authClient.SendAuthorizedAsync(requestFactory, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var problem = await ReadProblemAsync(response, cancellationToken);
            throw new ApiClientException(response.StatusCode, ProblemMessage(problem, response), problem);
        }

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            ?? throw new ApiClientException(response.StatusCode, "The API returned an empty response.");
    }

    private static async Task<ApiProblemDetails?> ReadProblemAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ApiProblemDetails>(JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string ProblemMessage(ApiProblemDetails? problem, HttpResponseMessage response)
    {
        if (!string.IsNullOrWhiteSpace(problem?.Detail)) return problem.Detail;
        if (problem?.Errors is { Count: > 0 })
            return string.Join(" ", problem.Errors.Values.SelectMany(messages => messages));
        return problem?.Title ?? $"The API returned {(int)response.StatusCode} {response.ReasonPhrase}.";
    }

    private static string WithQuery(string path, params (string Name, string? Value)[] values)
    {
        var query = string.Join("&", values
            .Where(value => !string.IsNullOrWhiteSpace(value.Value))
            .Select(value => $"{Uri.EscapeDataString(value.Name)}={Uri.EscapeDataString(value.Value!)}"));
        return query.Length == 0 ? path : $"{path}?{query}";
    }

    private static string? Date(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
