using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AvaloniaApp.Services;
using AvaloniaApp.ViewModels;

namespace AvaloniaApp.Tests;

[TestClass]
public sealed class StoreApiClientTests
{
    [TestMethod]
    public async Task NextCustomerAccountNumberUsesPreviewEndpoint()
    {
        string? requestedPath = null;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requestedPath = request.RequestUri.AbsolutePath;
            return Json(new NextCustomerAccountNumberResponse("ACCT-005"));
        });
        await auth.LoginAsync("admin", "password");

        var result = await new StoreApiClient(auth).GetNextCustomerAccountNumberAsync();

        Assert.AreEqual("ACCT-005", result.AccountNumber);
        Assert.AreEqual("/api/customers/next-account-number", requestedPath);
    }

    [TestMethod]
    public async Task OilServiceRatesStartAtVersionZeroAndKeepTheDraftOnConflict()
    {
        var rates = new OilServiceSettingsResponse(500, 250, 1500, 3, Guid.NewGuid(), DateTime.UtcNow);
        var writes = new List<SaveOilServiceSettingsRequest>();
        var configured = false;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            Assert.AreEqual("/api/oil-services/settings", request.RequestUri.AbsolutePath);
            if (request.Method == HttpMethod.Put)
            {
                var body = request.Content!.ReadFromJsonAsync<SaveOilServiceSettingsRequest>().GetAwaiter().GetResult()!;
                writes.Add(body);
                if (body.ExpectedVersion == 0)
                {
                    configured = true;
                    return Json(rates);
                }
                return new HttpResponseMessage(HttpStatusCode.Conflict);
            }
            if (configured) return Json(rates);
            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = JsonContent.Create(new ApiProblemDetails(null, "Oil Service rates not configured", 404, null, null, null))
            };
        });
        await auth.LoginAsync("admin", "password");
        var viewModel = new OilServicesViewModel(new StoreApiClient(auth), new TestNotificationService());

        Assert.AreEqual("No rates saved", viewModel.SavedRateStatus);
        Assert.IsFalse(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.CanSaveRates);
        Assert.IsFalse(viewModel.TryPrepareSave(out _));
        Assert.AreEqual("—", viewModel.CustomerSuppliedPreview);
        Assert.AreEqual($"₱{0m:N2}", viewModel.StoreProductPreview);
        viewModel.CustomerSuppliedLaborPrice = 500;
        viewModel.StoreProductLaborPrice = 501;
        viewModel.TransmissionDialysisPrice = 1500;
        Assert.IsTrue(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.TryPrepareSave(out _));
        Assert.IsTrue(viewModel.HasRateMessage);
        viewModel.StoreProductLaborPrice = 250;
        Assert.IsFalse(viewModel.HasRateMessage);
        Assert.IsTrue(viewModel.TryPrepareSave(out var initial));
        await viewModel.SaveAsync(initial);
        Assert.AreEqual(0UL, writes.Single().ExpectedVersion);
        Assert.IsFalse(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.CanSaveRates);
        StringAssert.StartsWith(viewModel.SavedRateStatus, "Last updated ");
        Assert.AreEqual("Rates saved.", viewModel.StatusMessage);
        viewModel.CustomerSuppliedLaborPrice = 600;
        Assert.IsFalse(viewModel.HasRateMessage);
        viewModel.StoreProductLaborPrice = 300;
        viewModel.TransmissionDialysisPrice = -1;
        Assert.AreEqual("—", viewModel.DialysisPreview);
        Assert.IsFalse(viewModel.TryPrepareSave(out _));
        viewModel.DiscardRatesCommand.Execute(null);
        Assert.AreEqual(500m, viewModel.CustomerSuppliedLaborPrice);
        Assert.AreEqual(250m, viewModel.StoreProductLaborPrice);
        Assert.AreEqual(1500m, viewModel.TransmissionDialysisPrice);
        Assert.AreEqual("", viewModel.StatusMessage);
        Assert.AreEqual(1, writes.Count);
        Assert.IsFalse(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.CanSaveRates);
        viewModel.TransmissionDialysisPrice = 1600;
        Assert.IsTrue(viewModel.CanSaveRates);
        Assert.AreEqual($"₱{1600m:N2}", viewModel.DialysisPreview);
        Assert.IsTrue(viewModel.TryPrepareSave(out var edit));
        await viewModel.SaveAsync(edit);
        Assert.AreEqual(3UL, writes[1].ExpectedVersion);
        Assert.AreEqual(1600m, viewModel.TransmissionDialysisPrice);
        Assert.IsFalse(viewModel.CanEditRates);
        Assert.IsTrue(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.CanSaveRates);
        Assert.IsTrue(viewModel.CanReloadRates);
        Assert.IsTrue(viewModel.ShowPricingPreview);
        Assert.AreEqual("Saved rates unavailable", viewModel.SavedRateStatus);

        await viewModel.LoadCommand.ExecuteAsync(null);
        Assert.AreEqual(1500m, viewModel.TransmissionDialysisPrice);
        Assert.IsTrue(viewModel.CanEditRates);
        Assert.IsFalse(viewModel.HasUnsavedRates);
        Assert.IsFalse(viewModel.CanReloadRates);
    }

    [TestMethod]
    public async Task OilServiceRatesExposeSeparateLoadingAndSavingStates()
    {
        var rates = new OilServiceSettingsResponse(500, 250, 1500, 1, Guid.NewGuid(), DateTime.UtcNow);
        var loadResponse = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saveResponse = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var delayReload = false;
        var handler = new AsyncStubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login"))
                return Task.FromResult(Json(Tokens("access", "refresh")));
            if (request.Method == HttpMethod.Put) return saveResponse.Task;
            return delayReload ? loadResponse.Task : Task.FromResult(Json(rates));
        });
        var auth = new AuthApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://test/") }, new AuthSession());
        await auth.LoginAsync("user", "password");
        var viewModel = new OilServicesViewModel(new StoreApiClient(auth), new TestNotificationService());

        delayReload = true;
        var reload = viewModel.LoadCommand.ExecuteAsync(null);
        Assert.IsTrue(viewModel.IsLoadingRates);
        Assert.IsFalse(viewModel.IsSavingRates);
        Assert.IsFalse(viewModel.CanEditRates);
        loadResponse.SetResult(Json(rates));
        await reload;

        viewModel.TransmissionDialysisPrice = 1600;
        Assert.IsTrue(viewModel.TryPrepareSave(out var request));
        var save = viewModel.SaveAsync(request);
        Assert.IsFalse(viewModel.IsLoadingRates);
        Assert.IsTrue(viewModel.IsSavingRates);
        Assert.IsFalse(viewModel.CanEditRates);
        saveResponse.SetResult(Json(rates with { Version = 2 }));
        await save;

        Assert.IsFalse(viewModel.IsBusy);
        Assert.IsTrue(viewModel.CanEditRates);
    }

    [TestMethod]
    public async Task RunningBalancesLoadsAllActivityAndSupportsSearchingUsedPlates()
    {
        var id = Guid.NewGuid();
        var firstActivity = new DateTime(2026, 9, 30, 16, 0, 0, DateTimeKind.Utc);
        var balance = new CustomerRunningBalanceResponse(id, "ACCT-001", "Maria Santos", true, 0, 320, 50, 270,
            firstActivity, null, firstActivity, ["ABC 123"]);
        var empty = new CustomerRunningBalanceResponse(Guid.NewGuid(), "ACCT-002", "Empty Account", true, 0, 0, 0, 0,
            null, null, VehiclesUsed: []);
        var paths = new List<string>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            paths.Add(request.RequestUri.PathAndQuery);
            if (request.RequestUri.AbsolutePath.EndsWith("/running-balances")) return Json(new[] { balance, empty });
            return Json(new CustomerLedgerPageResponse(balance with { VehiclesUsed = null }, [], 1, 10, 0));
        });
        await auth.LoginAsync("admin", "password");
        var model = new CustomerRunningBalancesViewModel(new StoreApiClient(auth), new TestNotificationService());

        await model.LoadCommand.ExecuteAsync(null);
        Assert.HasCount(2, model.Rows);
        model.NonzeroOnly = true;
        Assert.HasCount(1, model.Rows);
        model.Search = "abc 123";
        model.SelectedAccount = model.Rows.Single();
        var ledger = model.CreateLedger();
        Assert.IsNotNull(ledger);
        await ledger.ReloadCommand.ExecuteAsync(null);

        Assert.AreEqual(270m, ledger.Summary.ClosingBalance);
        Assert.AreEqual("/api/customer-statements/running-balances", paths[0]);
        StringAssert.Contains(paths[1], $"{id}/statement-ledger?fromDate=2026-10-01&toDate=");
    }

    [TestMethod]
    public async Task LedgerAppliesCompletePeriodFromPageOneAndOnlyEnablesExportForLoadedDates()
    {
        var account = new CustomerRunningBalanceResponse(Guid.NewGuid(), "ACCT-001", "Sample Customer", true,
            0, 320, 50, 270, null, null);
        var queries = new List<string>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            queries.Add(request.RequestUri.Query);
            var page = request.RequestUri.Query.Contains("&page=2&") ? 2 : 1;
            return Json(new CustomerLedgerPageResponse(account, [], page, 10, 15));
        });
        await auth.LoginAsync("admin", "password");
        var ledger = new CustomerLedgerViewModel(new StoreApiClient(auth), new TestNotificationService(), account,
            new(2026, 9, 1), new(2026, 10, 31));

        Assert.IsFalse(ledger.CanExport);
        await ledger.ReloadCommand.ExecuteAsync(null);
        Assert.IsTrue(ledger.CanExport);
        await ledger.NextCommand.ExecuteAsync(null);
        Assert.AreEqual(2, ledger.Page);

        ledger.FromDate = StoreDateTime.AtStoreMidnight(new DateTime(2026, 10, 1));
        ledger.ToDate = null;
        Assert.IsFalse(ledger.CanApplyPeriod);
        Assert.IsFalse(ledger.CanExport);
        await ledger.ApplyPeriodCommand.ExecuteAsync(null);
        Assert.HasCount(2, queries);

        ledger.ToDate = StoreDateTime.AtStoreMidnight(new DateTime(2026, 10, 31));
        Assert.IsTrue(ledger.CanApplyPeriod);
        Assert.IsFalse(ledger.CanExport);
        await ledger.ApplyPeriodCommand.ExecuteAsync(null);

        Assert.AreEqual("?fromDate=2026-10-01&toDate=2026-10-31&page=1&pageSize=10", queries[^1]);
        Assert.AreEqual(1, ledger.Page);
        Assert.IsTrue(ledger.CanExport);
    }

    [TestMethod]
    public async Task OilServiceEstimateSendsIdsAndReplacesStaleQuotesWhenDraftChanges()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-001", "Maria Santos", null, null, null, null,
            true, 1, 0, null, true, true, new(ApiOilServiceDiscountType.Percentage, ApiOilServiceDiscountScope.ServiceOnly, 10, "Approved"));
        var vehicle = new CustomerVehicleResponse(Guid.NewGuid(), customer.Id, "ABC 123", null, true, 1);
        OilServiceQuoteRequest? written = null;
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        jsonOptions.Converters.Add(new JsonStringEnumConverter());
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (request.RequestUri.AbsolutePath.EndsWith("/vehicles")) return Json(new[] { vehicle });
            Assert.AreEqual("/api/oil-services/quote", request.RequestUri.AbsolutePath);
            written = request.Content!.ReadFromJsonAsync<OilServiceQuoteRequest>(jsonOptions).GetAwaiter().GetResult();
            return Json(new OilServiceQuoteResponse(ApiOilServicePricingMode.DialysisIncludesChangeOil, 1500, 150, 0, 1500,
                150, 1350, true, []));
        });
        await auth.LoginAsync("admin", "password");
        var model = new OilServiceEstimateViewModel(new StoreApiClient(auth))
        {
            SelectedCustomer = customer, SelectedVehicle = vehicle, ServiceType = ApiOilServiceType.TransmissionDialysis
        };
        Assert.IsFalse(model.ApplyDiscount);
        model.ApplyDiscount = true;
        model.DiscountType = ApiOilServiceDiscountType.Percentage;
        model.DiscountValue = 10;
        model.DiscountReason = "Entered by cashier";
        await model.PreviewCommand.ExecuteAsync(null);

        Assert.IsNotNull(written);
        Assert.AreEqual(vehicle.Id, written.CustomerVehicleId);
        Assert.AreEqual(new CustomerServiceDiscount(ApiOilServiceDiscountType.Percentage,
            ApiOilServiceDiscountScope.ServiceAndProducts, 10, "Entered by cashier"), written.Discount);
        Assert.AreEqual(1350m, model.Quote?.Total);
        model.ServiceType = ApiOilServiceType.ChangeOil;
        Assert.IsFalse(model.HasQuote);
    }

    [TestMethod]
    public async Task OilServiceQuickCreateOffersExistingAccountForDuplicatePlate()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-001", "Maria Santos", null, null, null, null,
            true, 1, 0, null);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/customers", request.RequestUri.AbsolutePath);
            StringAssert.Contains(Uri.UnescapeDataString(request.RequestUri.Query), "plateOrUnit=ABC 123");
            return Json(new CustomerPageResponse([customer], 1, 100, 1));
        });
        await auth.LoginAsync("admin", "password");
        var model = new OilServiceEstimateViewModel(new StoreApiClient(auth))
        {
            NewCustomerName = "Would be a duplicate", NewPhone = "0123456", NewPlate = " ABC 123 "
        };
        await model.CreateCustomerAndVehicleCommand.ExecuteAsync(null);
        Assert.AreEqual(customer, model.Customers.Single());
        StringAssert.Contains(model.Message, "already exists");
    }

    [TestMethod]
    public async Task OilServicePurchaseOrderRetriesTheSameDraftAfterAnUncertainResult()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-001", "Maria Santos", null, null, null, null,
            true, 1, 0, null, true);
        var vehicle = new CustomerVehicleResponse(Guid.NewGuid(), customer.Id, "ABC 123", null, true, 1);
        var writes = new List<string>();
        var (auth, _) = Client(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (path.EndsWith("/vehicles")) return Json(new[] { vehicle });
            if (path.EndsWith("/quote"))
                return Json(new OilServiceQuoteResponse(ApiOilServicePricingMode.CustomerSupplied, 500, 0, 0, 500, 0, 500, true, []));
            Assert.AreEqual("/api/oil-services/jobs", path);
            writes.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (writes.Count == 1) throw new HttpRequestException("No response");
            var job = new OilServiceJobSummaryResponse(Guid.NewGuid(), "SVC-001", customer.Name, customer.AccountNumber,
                vehicle.PlateOrUnitNumber, "PO-001", ApiOilServiceType.ChangeOil, ApiOilServicePricingMode.CustomerSupplied,
                ApiCustomerAccountChargeStatus.Posted, 500, 0, 500, "Admin", DateTime.UtcNow);
            return Json(new OilServiceJobDetailsResponse(job, "CCHG-001", null, null, null, null, true, null, [], []));
        });
        await auth.LoginAsync("admin", "password");
        var model = new OilServiceEstimateViewModel(new StoreApiClient(auth))
        {
            SelectedCustomer = customer, SelectedVehicle = vehicle, PurchaseOrderNumber = "PO-001"
        };
        await model.PreviewCommand.ExecuteAsync(null);
        Assert.IsTrue(model.TryPreparePurchaseOrder(out var first));
        await model.PostPurchaseOrderAsync(first);
        Assert.IsTrue(model.IsDraftLocked);
        Assert.IsTrue(model.TryPreparePurchaseOrder(out var retry));
        Assert.AreEqual(first.IdempotencyKey, retry.IdempotencyKey);
        await model.PostPurchaseOrderAsync(retry);
        Assert.IsFalse(model.IsDraftLocked);
        Assert.AreEqual(writes[0], writes[1]);
        StringAssert.Contains(model.Message, "SVC-001");
    }

    [TestMethod]
    public async Task CustomerPlateLookupAndDefaultDiscountUseBackendContracts()
    {
        var customerId = Guid.NewGuid();
        Uri? lookup = null;
        string? body = null;
        var customer = new CustomerResponse(customerId, "ACCT-007", "Customer", null, null, null, null, true, 4,
            0, null, true, true, new(ApiOilServiceDiscountType.FixedAmount, ApiOilServiceDiscountScope.ServiceAndProducts, 15m, "Approved"));
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (request.Method == HttpMethod.Get)
            {
                lookup = request.RequestUri;
                return Json(new CustomerPageResponse([customer], 1, 100, 1));
            }
            Assert.AreEqual($"/api/customers/{customerId}", request.RequestUri.AbsolutePath);
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Json(customer);
        });
        await auth.LoginAsync("admin", "password");
        var client = new StoreApiClient(auth);

        var found = await client.GetCustomersAsync(plateOrUnit: "TJN 800");
        StringAssert.Contains(lookup!.Query, "plateOrUnit=TJN%20800");
        Assert.AreEqual(customer.DefaultServiceDiscount, found.Items.Single().DefaultServiceDiscount);

        await client.UpdateCustomerAsync(customerId, new(customer.AccountNumber, customer.Name, null, null, null, null,
            customer.Version, DefaultServiceDiscount: customer.DefaultServiceDiscount));
        StringAssert.Contains(body!, "\"type\":\"FixedAmount\"");
        StringAssert.Contains(body!, "\"scope\":\"ServiceAndProducts\"");
        await client.UpdateCustomerAsync(customerId, new(customer.AccountNumber, customer.Name, null, null, null, null,
            customer.Version, AllowPurchaseOrders: false, ClearDefaultServiceDiscount: true));
        StringAssert.Contains(body!, "\"allowPurchaseOrders\":false");
        StringAssert.Contains(body!, "\"clearDefaultServiceDiscount\":true");
    }

    [TestMethod]
    public async Task CustomerAccountsLeavesLoadingStateOnFailureAndRecoversOnRetry()
    {
        var failLoad = true;
        var (auth, _) = Client(request => request.RequestUri!.AbsolutePath switch
        {
            "/api/auth/login" => Json(Tokens("access", "refresh")),
            "/api/customers" when failLoad => new HttpResponseMessage(HttpStatusCode.Forbidden),
            "/api/customers" => Json(new CustomerPageResponse([], 1, 100, 0)),
            "/api/customers/next-account-number" => Json(new NextCustomerAccountNumberResponse("ACCT-001")),
            _ => throw new InvalidOperationException($"Unexpected request: {request.RequestUri}")
        });
        await auth.LoginAsync("user", "password");
        var viewModel = new CustomerAccountsViewModel(new StoreApiClient(auth), new TestNotificationService());

        Assert.IsFalse(viewModel.IsBusy);
        Assert.IsNotNull(viewModel.ErrorMessage);
        Assert.AreEqual("Customer accounts could not be loaded.", viewModel.StatusMessage);
        Assert.AreEqual("Assigned when saved", viewModel.AccountNumberDisplay);

        failLoad = false;
        await viewModel.LoadAsync();

        Assert.IsNull(viewModel.ErrorMessage);
        Assert.AreEqual("Loaded 0 customer accounts.", viewModel.StatusMessage);
        Assert.AreEqual("ACCT-001", viewModel.AccountNumberDisplay);
    }

    [TestMethod]
    public async Task CustomerCreationKeepsDraftOnFailureAndRefreshesWithoutSelectingNewRow()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-001", "New customer", null, null, null, null, true, 1, 0m, null);
        var rejectCreate = true;
        var created = false;
        var (auth, _) = Client(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/customers")
            {
                if (rejectCreate) return new HttpResponseMessage(HttpStatusCode.Forbidden);
                created = true;
                return Json(customer);
            }

            return request.RequestUri!.AbsolutePath switch
            {
                "/api/auth/login" => Json(Tokens("access", "refresh")),
                "/api/customers" => Json(new CustomerPageResponse(created ? [customer] : [], 1, 100, created ? 1 : 0)),
                "/api/customers/next-account-number" => Json(new NextCustomerAccountNumberResponse(created ? "ACCT-002" : "ACCT-001")),
                _ => throw new InvalidOperationException($"Unexpected request: {request.RequestUri}")
            };
        });
        await auth.LoginAsync("user", "password");
        var viewModel = new CustomerAccountsViewModel(new StoreApiClient(auth), new TestNotificationService());
        viewModel.CustomerName = customer.Name;

        await viewModel.SaveCustomerCommand.ExecuteAsync(null);
        Assert.IsFalse(created);
        Assert.AreEqual(customer.Name, viewModel.CustomerName);
        Assert.IsTrue(viewModel.CanSaveCustomer);

        rejectCreate = false;
        await viewModel.SaveCustomerCommand.ExecuteAsync(null);
        Assert.AreEqual(customer.Id, viewModel.Customers.Single().Id);
        Assert.AreEqual("ACCT-002", viewModel.AccountNumberDisplay);
        Assert.AreEqual("", viewModel.CustomerName);
        Assert.IsNull(viewModel.SelectedCustomer);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task CustomerEditorOnlySendsPolicyChangesForAdmin(bool isAdmin)
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-008", "Customer", null, null, null, null, true, 6,
            0, null, true, true, new(ApiOilServiceDiscountType.Percentage, ApiOilServiceDiscountScope.ServiceOnly, 10m, "Approved"));
        SaveCustomerRequest? saved = null;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (request.Method == HttpMethod.Put)
            {
                saved = request.Content!.ReadFromJsonAsync<SaveCustomerRequest>().GetAwaiter().GetResult();
                return Json(customer);
            }
            return request.RequestUri.AbsolutePath switch
            {
                "/api/customers" => Json(new CustomerPageResponse([customer], 1, 100, 1)),
                "/api/customers/next-account-number" => Json(new NextCustomerAccountNumberResponse("ACCT-009")),
                _ => Json(Array.Empty<CustomerVehicleResponse>())
            };
        });
        await auth.LoginAsync("user", "password");
        var viewModel = new CustomerAccountsViewModel(new StoreApiClient(auth), new TestNotificationService(),
            canManageCustomers: true, canManageServicePolicy: isAdmin);
        viewModel.SelectedCustomer = viewModel.Customers.Single();

        viewModel.CustomerName = "Updated customer";
        viewModel.AllowPurchaseOrders = false;
        await viewModel.SaveCustomerCommand.ExecuteAsync(null);

        Assert.IsNotNull(saved);
        Assert.AreEqual("Updated customer", saved.Name);
        Assert.IsFalse(saved.ClearDefaultServiceDiscount);
        Assert.AreEqual(isAdmin ? false : (bool?)null, saved.AllowPurchaseOrders);
        Assert.IsNull(saved.FreeChangeOilLabor);
        Assert.IsNull(saved.DefaultServiceDiscount);
    }

    [TestMethod]
    public async Task CustomerAndVehicleManagementUseNestedRoutes()
    {
        var customerId = Guid.NewGuid();
        var vehicleId = Guid.NewGuid();
        var requests = new List<(HttpMethod Method, string Path)>();
        var vehicle = new CustomerVehicleResponse(vehicleId, customerId, "TJN 800", "Truck", true, 2);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requests.Add((request.Method, request.RequestUri.AbsolutePath));
            return request.Method == HttpMethod.Put ? Json(vehicle) : new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        await auth.LoginAsync("admin", "password");
        var client = new StoreApiClient(auth);

        await client.DeactivateCustomerAsync(customerId);
        await client.ReactivateCustomerAsync(customerId);
        await client.UpdateCustomerVehicleAsync(customerId, vehicleId, new("TJN 800", "Truck", 1));
        await client.DeactivateCustomerVehicleAsync(customerId, vehicleId);
        await client.ReactivateCustomerVehicleAsync(customerId, vehicleId);

        CollectionAssert.AreEqual(new[]
        {
            (HttpMethod.Post, $"/api/customers/{customerId}/deactivate"),
            (HttpMethod.Post, $"/api/customers/{customerId}/reactivate"),
            (HttpMethod.Put, $"/api/customers/{customerId}/vehicles/{vehicleId}"),
            (HttpMethod.Post, $"/api/customers/{customerId}/vehicles/{vehicleId}/deactivate"),
            (HttpMethod.Post, $"/api/customers/{customerId}/vehicles/{vehicleId}/reactivate")
        }, requests.ToArray());
    }

    [TestMethod]
    public void FuelPricesDisplayThreeDecimalPlaces()
    {
        var now = DateTime.UtcNow;
        var fuel = new FuelProductResponse(Guid.NewGuid(), "XCS", 1, true,
            90.330m, now, Guid.NewGuid(), now, Guid.NewGuid(), now);
        var history = new FuelPriceResponse(Guid.NewGuid(), fuel.Id, 90.330m, now, Guid.NewGuid(), "Admin", now);

        Assert.AreEqual("₱90.330/L", fuel.CurrentPriceDisplay);
        Assert.AreEqual("₱90.330/L", history.PriceDisplay);
    }

    [TestMethod]
    public async Task FuelPricingUsesAdminCrudAndAppendOnlyPriceEndpoints()
    {
        var fuelId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var requests = new List<(HttpMethod Method, string Path, string? Body)>();
        var fuel = new FuelProductResponse(fuelId, "Diesel", 1, true,
            58.75m, now, Guid.NewGuid(), now, Guid.NewGuid(), now);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            var body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
            requests.Add((request.Method, request.RequestUri.AbsolutePath, body));
            if (request.RequestUri.AbsolutePath.EndsWith("/prices") && request.Method == HttpMethod.Get)
                return Json(new FuelPricePageResponse([
                    new FuelPriceResponse(Guid.NewGuid(), fuelId, 59.10m, now, Guid.NewGuid(), "Admin", now)
                ], 1, 100, 1));
            if (request.RequestUri.AbsolutePath.EndsWith("/prices")) return Json(fuel with { CurrentPrice = 59.10m });
            return Json(fuel);
        });
        await auth.LoginAsync("admin", "password");
        var client = new StoreApiClient(auth);

        await client.CreateFuelAsync(new("Diesel", 1, 58.75m));
        var changed = await client.ChangeFuelPriceAsync(fuelId, new(59.10m));
        var history = await client.GetFuelPriceHistoryAsync(fuelId);

        Assert.AreEqual(59.10m, changed.CurrentPrice);
        Assert.AreEqual(59.10m, history.Items.Single().PricePerLiter);
        CollectionAssert.AreEqual(
            new[]
            {
                (HttpMethod.Post, "/api/fuels"),
                (HttpMethod.Post, $"/api/fuels/{fuelId}/prices"),
                (HttpMethod.Get, $"/api/fuels/{fuelId}/prices")
            },
            requests.Select(request => (request.Method, request.Path)).ToArray());
        StringAssert.Contains(requests[0].Body!, "\"initialPrice\":58.75");
        StringAssert.Contains(requests[1].Body!, "\"pricePerLiter\":59.10");
    }

    [TestMethod]
    public async Task CustomerAccountChargeUsesNestedEndpointAndPreservesMixedLineReferences()
    {
        Uri? requestedUri = null;
        string? body = null;
        var customerId = Guid.NewGuid();
        var productUnitId = Guid.NewGuid();
        var fuelId = Guid.NewGuid();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requestedUri = request.RequestUri;
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            var line = new CustomerAccountChargeLineResponse(Guid.NewGuid(), 1, "Diesel", 1000, "L", 10, 10000);
            return Json(new CustomerAccountChargeResponse(Guid.NewGuid(), "CCHG-000001", customerId, "ACCT-1",
                "Maria Santos", null, null, new DateOnly(2026, 10, 10), "INV-1001", null, 10000,
                ApiCustomerAccountChargeStatus.Posted, Guid.NewGuid(), "Admin", DateTime.UtcNow, null, null, null,
                null, [line], 0, 10000, true));
        });
        await auth.LoginAsync("admin", "password");

        var response = await new StoreApiClient(auth).CreateCustomerAccountChargeAsync(customerId,
            new(Guid.NewGuid(), new DateOnly(2026, 10, 10), "INV-1001", null, null,
                [new(null, 2, null, null, productUnitId), new(null, 1000, null, null, null, fuelId),
                 new("Lubricant service", 1, "Job", 500)]));

        Assert.AreEqual("CCHG-000001", response.ChargeNumber);
        StringAssert.EndsWith(requestedUri!.AbsolutePath, $"/api/customers/{customerId}/account-charges");
        StringAssert.Contains(body!, $"\"productUnitId\":\"{productUnitId}\"");
        StringAssert.Contains(body!, $"\"fuelProductId\":\"{fuelId}\"");
        StringAssert.Contains(body!, "\"particular\":\"Lubricant service\"");
    }

    [TestMethod]
    public async Task SaleRetryCreatesFreshJsonRequestAndSerializesEnumAsString()
    {
        var saleCalls = 0;
        var bodies = new List<string>();
        var requests = new List<HttpRequestMessage>();
        var session = new AuthSession();
        var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access-1", "refresh-1"));
            if (request.RequestUri.AbsolutePath.EndsWith("/refresh")) return Json(Tokens("access-2", "refresh-2"));
            if (request.RequestUri.AbsolutePath.EndsWith("/sales"))
            {
                requests.Add(request);
                bodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                saleCalls++;
                return saleCalls == 1
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : Json(SaleResponse());
            }
            throw new InvalidOperationException(request.RequestUri.ToString());
        });
        var auth = new AuthApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://test/") }, session);
        await auth.LoginAsync("cashier", "password");
        var client = new StoreApiClient(auth);

        var result = await client.CreateSaleAsync(new CreateSaleRequest(
            Guid.NewGuid(), ApiCustomerType.Employee, ApiPaymentMethod.EmployeeOwed,
            [new CreateSaleLineRequest(Guid.NewGuid(), 2)], Guid.NewGuid(), EmployeePin: "0047"));

        Assert.AreEqual("SALE-1", result.SaleNumber);
        Assert.AreEqual(2, saleCalls);
        Assert.AreNotSame(requests[0], requests[1]);
        Assert.AreEqual(bodies[0], bodies[1]);
        StringAssert.Contains(bodies[0], "\"customerType\":\"Employee\"");
        StringAssert.Contains(bodies[0], "\"paymentMethod\":\"EmployeeOwed\"");
        StringAssert.Contains(bodies[0], "\"employeePin\":\"0047\"");
    }

    [TestMethod]
    public async Task ExactBarcodePreservesLeadingZeros()
    {
        Uri? requestedUri = null;
        var (auth, session) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requestedUri = request.RequestUri;
            return Json(PosProduct());
        });
        await auth.LoginAsync("inventory", "password");

        var product = await new StoreApiClient(auth).GetProductByBarcodeAsync("0000123");

        Assert.AreEqual("Product", product.Name);
        StringAssert.EndsWith(requestedUri!.AbsolutePath, "/0000123");
        Assert.IsTrue(session.IsAuthenticated);
    }

    [TestMethod]
    public async Task ReceivingBarcodeUsesInventoryLookupAndPreservesLeadingZeros()
    {
        Uri? requestedUri = null;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requestedUri = request.RequestUri;
            return Json(PosProduct());
        });
        await auth.LoginAsync("inventory", "password");

        await new StoreApiClient(auth).GetProductForReceivingByBarcodeAsync("0000123");

        StringAssert.EndsWith(requestedUri!.AbsolutePath, "/products/receiving/by-barcode/0000123");
    }

    [TestMethod]
    public async Task ReceiveStockSerializesRegularPriceReceiptAndLotFields()
    {
        string? body = null;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return Json(new StockReceiptResponse(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "piece", 2, 1, 2, 0, 2, 2, DateTime.UtcNow));
        });
        await auth.LoginAsync("inventory", "password");

        var received = new DateTimeOffset(2026, 9, 24, 1, 30, 0, TimeSpan.Zero);
        await new StoreApiClient(auth).ReceiveStockAsync(new ReceiveStockRequest(
            Guid.NewGuid(), Guid.NewGuid(), 2, 10m, 12m, 11m, "INV-001", "Delivery",
            received, null, received.AddDays(2)));

        Assert.IsNotNull(body);
        StringAssert.Contains(body, "\"regularPrice\":12");
        Assert.IsFalse(body.Contains("\"sellingPrice\"", StringComparison.Ordinal));
        StringAssert.Contains(body, "\"reference\":\"INV-001\"");
        Assert.IsFalse(body.Contains("\"lotCode\"", StringComparison.Ordinal));
        StringAssert.Contains(body, "\"expiresAtUtc\":\"2026-09-26T01:30:00+00:00\"");
    }

    [TestMethod]
    public async Task ProductMutationEndpointsUseExactMethodsAndSerializeUpdateContract()
    {
        var product = CatalogProduct();
        var packageId = product.Units.Single(unit => !unit.IsBasePiece).Id;
        var requests = new List<(HttpMethod Method, string Path, string Query, string? Body)>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requests.Add((
                request.Method,
                request.RequestUri.AbsolutePath,
                request.RequestUri.Query,
                request.Content?.ReadAsStringAsync().GetAwaiter().GetResult()));
            if (request.Method == HttpMethod.Get)
                return Json(new PagedResponse<ProductResponse>([product], 1, 200, 1));
            return request.Method == HttpMethod.Put
                ? Json(product with { Name = "Updated" })
                : new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);
        var update = new UpdateProductRequest(
            product.SupplierId, ApiInventoryItemType.Supply, "SKU-2", "0002", "Updated", "Supplies", "piece",
            12.5m, 15, 14, 2, 3, 5, 4, product.Version,
            [new UpdateProductUnitRequest(packageId, "0012", "Case", 12, 170, 160, false)], false, false);

        var updated = await client.UpdateProductAsync(product.Id, update);
        await client.DeactivateProductAsync(product.Id);
        await client.ReactivateProductAsync(product.Id);
        await client.GetProductsAsync(includeInactive: true, pageSize: 200);

        Assert.AreEqual("Updated", updated.Name);
        CollectionAssert.AreEqual(
            new[] { HttpMethod.Put, HttpMethod.Post, HttpMethod.Post, HttpMethod.Get },
            requests.Select(request => request.Method).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                $"/api/products/{product.Id}",
                $"/api/products/{product.Id}/deactivate",
                $"/api/products/{product.Id}/reactivate",
                "/api/products"
            },
            requests.Select(request => request.Path).ToArray());
        StringAssert.Contains(requests[0].Body!, "\"itemType\":\"Supply\"");
        StringAssert.Contains(requests[0].Body!, $"\"id\":\"{packageId}\"");
        StringAssert.Contains(requests[0].Body!, "\"pieceBarcode\":\"0002\"");
        StringAssert.Contains(requests[0].Body!, "\"isActive\":false");
        StringAssert.Contains(requests[0].Body!, $"\"version\":{product.Version}");
        StringAssert.Contains(requests[0].Body!, "\"isSellable\":false");
        StringAssert.Contains(requests[3].Query, "includeInactive=true");
    }

    [TestMethod]
    public async Task BarcodeAndSpoilageEndpointsUseExactContracts()
    {
        var productId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var requests = new List<(HttpMethod Method, Uri Uri, string? Body)>();
        var label = new BarcodeLabelDataResponse(productId, unitId, "Milk", "piece", "SKU-1", "200000000001", 25m);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requests.Add((request.Method, request.RequestUri, request.Content?.ReadAsStringAsync().GetAwaiter().GetResult()));
            if (request.RequestUri.AbsolutePath.EndsWith("/lots"))
                return Json<IReadOnlyList<InventoryLotBalanceResponse>>([new(
                    lotId, productId, unitId, "LOT-1", ApiInventoryStockLocation.Bodega, 5,
                    DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow.AddDays(1), false, false)]);
            if (request.RequestUri.AbsolutePath.EndsWith("/spoilage"))
                return Json(new SpoilageResponse(Guid.NewGuid(), productId, unitId, lotId,
                    ApiInventoryStockLocation.Bodega, 2, ApiSpoilageReason.Damaged, 0, 3, DateTimeOffset.UtcNow));
            return Json(label);
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);

        await client.GenerateProductBarcodeAsync(productId, unitId);
        await client.ReplaceProductBarcodeAsync(productId, unitId);
        await client.GetProductLabelDataAsync(productId, unitId);
        await client.GetInventoryLotsAsync(productId, ApiInventoryStockLocation.Bodega);
        await client.RecordSpoilageAsync(new RecordSpoilageRequest(
            productId, unitId, ApiInventoryStockLocation.Bodega, lotId, 2, ApiSpoilageReason.Damaged, "Crushed"));

        CollectionAssert.AreEqual(new[]
        {
            $"/api/products/{productId}/units/{unitId}/barcode/generate",
            $"/api/products/{productId}/units/{unitId}/barcode/replace",
            $"/api/products/{productId}/units/{unitId}/label-data",
            "/api/stock-movements/lots",
            "/api/stock-movements/spoilage"
        }, requests.Select(item => item.Uri.AbsolutePath).ToArray());
        StringAssert.Contains(requests[1].Body!, "\"confirmed\":true");
        StringAssert.Contains(requests[3].Uri.Query, "includeExpired=false");
        StringAssert.Contains(requests[4].Body!, "\"reason\":\"Damaged\"");
        StringAssert.Contains(requests[4].Body!, $"\"lotId\":\"{lotId}\"");
    }

    [TestMethod]
    public async Task SupplierCrudEndpointsUseExactMethodsQueriesAndContracts()
    {
        var supplier = new SupplierResponse(Guid.NewGuid(), "Supplier", "Ana", "0917", true);
        var requests = new List<(HttpMethod Method, string Path, string Query, string? Body)>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requests.Add((request.Method, request.RequestUri.AbsolutePath, request.RequestUri.Query,
                request.Content?.ReadAsStringAsync().GetAwaiter().GetResult()));
            if (request.Method == HttpMethod.Get) return Json(new[] { supplier });
            if (request.Method is { } method && (method == HttpMethod.Post || method == HttpMethod.Put) &&
                !request.RequestUri.AbsolutePath.EndsWith("/reactivate")) return Json(supplier);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);

        await client.CreateSupplierAsync(new CreateSupplierRequest("Supplier", "Ana", "0917"));
        await client.UpdateSupplierAsync(supplier.Id, new UpdateSupplierRequest("Updated", null, "0999"));
        await client.DeactivateSupplierAsync(supplier.Id);
        await client.ReactivateSupplierAsync(supplier.Id);
        await client.GetSuppliersAsync("vendor name", includeInactive: true);

        CollectionAssert.AreEqual(
            new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Post, HttpMethod.Get },
            requests.Select(request => request.Method).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "/api/suppliers",
                $"/api/suppliers/{supplier.Id}",
                $"/api/suppliers/{supplier.Id}",
                $"/api/suppliers/{supplier.Id}/reactivate",
                "/api/suppliers"
            },
            requests.Select(request => request.Path).ToArray());
        StringAssert.Contains(requests[0].Body!, "\"contactPerson\":\"Ana\"");
        StringAssert.Contains(requests[1].Body!, "\"name\":\"Updated\"");
        StringAssert.Contains(requests[1].Body!, "\"contactPerson\":null");
        StringAssert.Contains(requests[4].Query, "search=vendor%20name");
        StringAssert.Contains(requests[4].Query, "includeInactive=true");
    }

    [TestMethod]
    public async Task ProblemDetailsAreAvailableOnApiClientException()
    {
        var (auth, _) = Client(request => request.RequestUri!.AbsolutePath.EndsWith("/login")
            ? Json(Tokens("access", "refresh"))
            : new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    "{\"title\":\"Validation failed\",\"detail\":\"Target must exceed reorder.\",\"status\":400,\"errors\":{\"targetStockLevel\":[\"Invalid target.\"]}}",
                    Encoding.UTF8,
                    "application/problem+json")
            });
        await auth.LoginAsync("inventory", "password");

        var exception = await Assert.ThrowsExactlyAsync<ApiClientException>(
            () => new StoreApiClient(auth).GetProductsAsync());

        Assert.AreEqual(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.AreEqual("Target must exceed reorder.", exception.Message);
        Assert.AreEqual("Invalid target.", exception.Problem!.Errors!["targetStockLevel"][0]);
    }

    [TestMethod]
    public async Task InventoryImportEndpointsSerializeContractAndEnumAsString()
    {
        var paths = new List<string>();
        var bodies = new List<string>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            paths.Add(request.RequestUri.AbsolutePath);
            bodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (request.RequestUri.AbsolutePath.EndsWith("/validate"))
                return Json(new InventoryImportValidationResult(true, [], new InventoryImportSummary(1, 1, 1, 0, 2, 3, 0)));
            return new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = JsonContent.Create(new InventoryImportCommitResult(false, Guid.Parse("11111111-1111-1111-1111-111111111111"),
                    new InventoryImportValidationResult(false,
                        [new InventoryImportIssue(7, "sku", "existingSku", "SKU already exists.")],
                        new InventoryImportSummary(1, 0, 1, 0, 2, 3, 1))))
            };
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);
        var importKey = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var request = new InventoryImportRequest(
            importKey,
            "legacy.xlsx",
            "abc123",
            [new InventoryImportSupplierRequest("supplier-a", "Supplier A", true, null, null)],
            [new InventoryImportProductRequest(
                7, "supplier-a", ApiInventoryItemType.Consumable, "SKU-1", "0001", "Product", "Category", "piece",
                1, 2, 1.5m, 0, 4, 3, 2, 2, 3, [])]);

        var validation = await client.ValidateInventoryImportAsync(request);
        var result = await client.ImportInventoryAsync(request);

        Assert.IsTrue(validation.IsValid);
        Assert.IsFalse(result.Committed);
        Assert.AreEqual("existingSku", result.Validation.Issues.Single().Code);
        CollectionAssert.AreEqual(new[] { "/api/inventory-imports/validate", "/api/inventory-imports" }, paths);
        Assert.IsTrue(bodies.All(body => body.Contains("\"itemType\":\"Consumable\"")));
        Assert.IsTrue(bodies.All(body => body.Contains("\"pieceBarcode\":\"0001\"")));
        Assert.IsTrue(bodies.All(body => body.Contains("\"importKey\":\"11111111-1111-1111-1111-111111111111\"")));
    }

    [TestMethod]
    public async Task BatchReceiptEndpointsSerializeExactRequestAndResponses()
    {
        var paths = new List<string>();
        var bodies = new List<string>();
        var key = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var row = new BatchReceiptPreviewRowResponse(
            [1, 2], "Supplier A", "0000123", Guid.NewGuid(), "Supplier A", Guid.NewGuid(), "Product", "SKU-1",
            Guid.NewGuid(), "case", 5, 12, 60, 10, 70, "Valid", []);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            paths.Add(request.RequestUri.AbsolutePath);
            bodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            if (request.RequestUri.AbsolutePath.EndsWith("/validate"))
                return Json(new BatchReceiptValidationResponse(key, "DR-1", "Delivery", true, [row], [],
                    new BatchReceiptValidationSummaryResponse(2, 1, 1, 60, 0, 0, 0)));
            return Json(new BatchReceiptResponse(
                Guid.NewGuid(), key, "DR-1", 2, 1, 1, 60, ["Supplier A"], DateTime.UtcNow, DateTime.UtcNow, false));
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);
        var request = new BatchReceiptRequest(key, "DR-1", "Delivery",
        [
            new BatchReceiptRecordRequest(1, "Supplier A", "0000123", 2),
            new BatchReceiptRecordRequest(2, "Supplier A", "0000123", 3)
        ]);

        var validation = await client.ValidateBatchReceiptAsync(request);
        var result = await client.ReceiveBatchAsync(request);

        Assert.IsTrue(validation.CanCommit);
        Assert.AreEqual(2, validation.Rows.Single().SourceRecords.Count);
        Assert.AreEqual(2, result.AcceptedRecordCount);
        CollectionAssert.AreEqual(new[] { "/api/stock-receipts/batch/validate", "/api/stock-receipts/batch" }, paths);
        Assert.IsTrue(bodies.All(body => body.Contains("\"idempotencyKey\":\"22222222-2222-2222-2222-222222222222\"")));
        Assert.IsTrue(bodies.All(body => body.Contains("\"reference\":\"DR-1\"")));
        Assert.IsTrue(bodies.All(body => body.Contains("\"notes\":\"Delivery\"")));
        Assert.IsTrue(bodies.All(body => body.Contains("\"records\":[{\"sourceRecord\":1,\"supplierLibrary\":\"Supplier A\",\"barcode\":\"0000123\",\"unitQuantity\":2")));
    }

    [TestMethod]
    public async Task BatchValidationDeserializesWarningAndErrorSeverityJson()
    {
        const string key = "33333333-3333-3333-3333-333333333333";
        var json = "{" +
            $"\"idempotencyKey\":\"{key}\",\"reference\":null,\"notes\":null,\"canCommit\":false," +
            "\"rows\":[],\"issues\":[" +
            "{\"code\":\"supplierLibraryNotFound\",\"field\":\"supplierLibrary\",\"sourceRecord\":1,\"message\":\"Uses registered supplier.\",\"severity\":\"Warning\"}," +
            "{\"code\":\"unknownBarcode\",\"field\":\"barcode\",\"sourceRecord\":2,\"message\":\"Barcode is unknown.\",\"severity\":\"Error\"}]," +
            "\"summary\":{\"inputRecordCount\":2,\"normalizedLineCount\":2,\"affectedProductCount\":1,\"totalBasePieces\":2,\"warningCount\":1,\"errorCount\":1,\"issueCount\":2}}";
        var (auth, _) = Client(request => request.RequestUri!.AbsolutePath.EndsWith("/login")
            ? Json(Tokens("access", "refresh"))
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        await auth.LoginAsync("inventory", "password");

        var response = await new StoreApiClient(auth).ValidateBatchReceiptAsync(
            new BatchReceiptRequest(Guid.Parse(key), null, null, [new(1, "Scanner", "0001", 1)]));

        CollectionAssert.AreEqual(new[] { "Warning", "Error" }, response.Issues.Select(issue => issue.Severity).ToArray());
        Assert.AreEqual(1, response.Summary.WarningCount);
        Assert.AreEqual(1, response.Summary.ErrorCount);
        Assert.AreEqual(2, response.Summary.IssueCount);
    }

    [TestMethod]
    public async Task BatchValidationProblemResponseIsExposed()
    {
        var (auth, _) = Client(request => request.RequestUri!.AbsolutePath.EndsWith("/login")
            ? Json(Tokens("access", "refresh"))
            : new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(
                    "{\"title\":\"Validation failed\",\"detail\":\"Batch request is invalid.\",\"status\":400,\"errors\":{\"records\":[\"At least one record is required.\"]}}",
                    Encoding.UTF8,
                    "application/problem+json")
            });
        await auth.LoginAsync("inventory", "password");

        var exception = await Assert.ThrowsExactlyAsync<ApiClientException>(() =>
            new StoreApiClient(auth).ValidateBatchReceiptAsync(new BatchReceiptRequest(Guid.NewGuid(), null, null, [])));

        Assert.AreEqual(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.AreEqual("Batch request is invalid.", exception.Message);
        Assert.AreEqual("At least one record is required.", exception.Problem!.Errors!["records"][0]);
    }

    [TestMethod]
    public async Task StockMovementHistorySendsServerPagingAndAuditFilters()
    {
        Uri? requestedUri = null;
        var movement = new StockMovementResponse(
            Guid.NewGuid(), Guid.NewGuid(), null, null, "Coffee", "SKU-1", "Supplier", "Receipt",
            12, 1, "case", "0001", 12, 0, 12, 0, 12, "DR-1", "Delivery",
            DateTime.UtcNow, Guid.NewGuid(), "Inventory User");
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            requestedUri = request.RequestUri;
            return Json(new PagedResponse<StockMovementResponse>([movement], 2, 20, 21));
        });
        await auth.LoginAsync("inventory", "password");

        var result = await new StoreApiClient(auth).GetStockMovementsAsync(
            "coffee", "Receipt", "DR-1", new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), 2, 20, "product", "asc");

        Assert.AreEqual(21, result.TotalCount);
        Assert.AreEqual("Inventory User", result.Items.Single().CreatedByName);
        StringAssert.Contains(requestedUri!.Query, "search=coffee");
        StringAssert.Contains(requestedUri.Query, "movementType=Receipt");
        StringAssert.Contains(requestedUri.Query, "reference=DR-1");
        StringAssert.Contains(requestedUri.Query, "page=2");
        StringAssert.Contains(requestedUri.Query, "pageSize=20");
        StringAssert.Contains(requestedUri.Query, "sortBy=product");
        StringAssert.Contains(requestedUri.Query, "sortDirection=asc");
        StringAssert.Contains(requestedUri.Query, "toUtcExclusive=");
    }

    [TestMethod]
    public async Task DeliveryHistorySendsServerFiltersAndReadsSnapshotDetail()
    {
        Uri? listUri = null;
        var batchId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var receiverId = Guid.NewGuid();
        var delivery = new DeliveryHistoryItemResponse(
            batchId, "INV 100/%_", ["Supplier A"], 2, 1, 1, 24, 120m,
            new DateTime(2025, 8, 26, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(2025, 8, 26, 0, 1, 0, DateTimeKind.Utc),
            receiverId, "Inventory User", "Completed");
        var line = new DeliveryHistoryLineResponse(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Product snapshot", "SKU-1",
            supplierId, "Supplier snapshot", "Scanner supplier", "0001", [1, 2],
            2, "case", 12, 24, 4m, 5m, 6m, 7m, 5m, 6m, 120m, null, null, false);
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (request.RequestUri.AbsolutePath.EndsWith($"/{batchId}"))
                return Json(new DeliveryHistoryDetailResponse(delivery, "Receipt notes", [line]));
            listUri = request.RequestUri;
            return Json(new PagedResponse<DeliveryHistoryItemResponse>([delivery], 2, 10, 11));
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);

        var page = await client.GetDeliveryHistoryAsync(
            "INV 100/%_", supplierId, receiverId,
            new DateTimeOffset(2025, 8, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2025, 9, 1, 0, 0, 0, TimeSpan.Zero),
            2, 10, "receiptNumber", "asc");
        var detail = await client.GetDeliveryHistoryDetailAsync(batchId);

        Assert.AreEqual(11, page.TotalCount);
        Assert.AreEqual("August 26, 2025 8:00 AM", page.Items.Single().DeliveryAtDisplay);
        Assert.AreEqual("Not available", detail.Lines.Single().BodegaChangeDisplay);
        var decodedQuery = Uri.UnescapeDataString(listUri!.Query);
        StringAssert.Contains(decodedQuery, "receiptNumber=INV 100/%_");
        StringAssert.Contains(decodedQuery, $"supplierId={supplierId}");
        StringAssert.Contains(decodedQuery, $"receivedByUserId={receiverId}");
        StringAssert.Contains(decodedQuery, "fromUtc=2025-08-01T00:00:00.0000000+00:00");
        StringAssert.Contains(decodedQuery, "sortBy=receiptNumber");
        StringAssert.Contains(decodedQuery, "sortDirection=asc");
        StringAssert.Contains(decodedQuery, "page=2");
        StringAssert.Contains(decodedQuery, "pageSize=10");
    }

    [TestMethod]
    public async Task ReportingEndpointsUseExpectedPathsAndUtcRange()
    {
        var uris = new List<Uri>();
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            uris.Add(request.RequestUri);
            return request.RequestUri.AbsolutePath switch
            {
                "/api/dashboard" => Json(Dashboard()),
                "/api/reports/sales" => Json(SalesReport()),
                "/api/reports/inventory" => Json(InventoryReport()),
                "/api/reports/orders" => Json(OrderReport()),
                "/api/reports/employee-purchases" => Json(EmployeePurchaseReport()),
                _ => throw new InvalidOperationException(request.RequestUri.ToString())
            };
        });
        await auth.LoginAsync("inventory", "password");
        var client = new StoreApiClient(auth);
        var from = new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

        await client.GetDashboardAsync();
        await client.GetSalesReportAsync(from, to);
        await client.GetInventoryReportAsync();
        await client.GetOrderReportAsync();
        await client.GetEmployeePurchaseReportAsync(from, to);

        CollectionAssert.AreEqual(
            new[] { "/api/dashboard", "/api/reports/sales", "/api/reports/inventory", "/api/reports/orders", "/api/reports/employee-purchases" },
            uris.Select(uri => uri.AbsolutePath).ToArray());
        StringAssert.Contains(uris[1].Query, "fromUtc=");
        StringAssert.Contains(uris[1].Query, "toUtcExclusive=");
    }

    [TestMethod]
    public async Task DashboardViewModelMapsApiSnapshotAndClearsDataOnFailure()
    {
        var dashboardCalls = 0;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            dashboardCalls++;
            return dashboardCalls == 1
                ? Json(Dashboard())
                : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{\"title\":\"Unavailable\",\"detail\":\"Database unavailable.\",\"status\":503}", Encoding.UTF8, "application/problem+json")
                };
        });
        await auth.LoginAsync("inventory", "password");
        var notifications = new TestNotificationService();
        var viewModel = new DashboardPageViewModel(new StoreApiClient(auth), notifications);
        while (viewModel.IsLoading) await Task.Delay(5);

        Assert.AreEqual("₱125.50", viewModel.TodaySalesDisplay);
        Assert.AreEqual(2, viewModel.TodayTransactions);
        Assert.AreEqual(7, viewModel.ShelfUnits);
        Assert.AreEqual("Product", viewModel.AttentionItems.Single().Name);
        Assert.AreEqual("August 26, 2025 8:00 AM", viewModel.RecentSales.Single().TimeDisplay);

        await viewModel.RefreshAsync();

        Assert.AreEqual(0, viewModel.TodayTransactions);
        Assert.AreEqual(0, viewModel.AttentionItems.Count);
        Assert.AreEqual("Database unavailable.", viewModel.ErrorMessage);
        Assert.AreEqual("Error", notifications.Notifications.Single().Type);
    }

    [TestMethod]
    public async Task ReportsViewModelCombinesApiSnapshotsAndExposesFailureState()
    {
        var fail = false;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (fail) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("{\"title\":\"Unavailable\",\"detail\":\"Reports unavailable.\",\"status\":503}", Encoding.UTF8, "application/problem+json")
            };
            return request.RequestUri.AbsolutePath switch
            {
                "/api/reports/sales" => Json(SalesReport()),
                "/api/reports/inventory" => Json(InventoryReport()),
                "/api/reports/orders" => Json(OrderReport()),
                _ => throw new InvalidOperationException(request.RequestUri.ToString())
            };
        });
        await auth.LoginAsync("inventory", "password");
        var viewModel = new ReportsViewModel(new StoreApiClient(auth));
        while (viewModel.IsLoading) await Task.Delay(5);

        Assert.IsNotNull(viewModel.Snapshot);
        Assert.AreEqual("₱500.00", viewModel.GrossSalesDisplay);
        Assert.AreEqual(3, viewModel.UnitsSold);
        Assert.AreEqual(15, viewModel.TotalInventoryUnits);
        Assert.AreEqual(4, viewModel.SuggestedOrderUnits);
        Assert.AreEqual("Product", viewModel.TopProducts.Single().ProductName);

        fail = true;
        await viewModel.RefreshAsync();

        Assert.IsNull(viewModel.Snapshot);
        Assert.AreEqual(0, viewModel.InventoryItems.Count);
        Assert.AreEqual("Reports unavailable.", viewModel.ErrorMessage);
    }

    [TestMethod]
    public async Task AccountChargeQueuesRapidScansAndAddsMeasuredFuel()
    {
        var unit = new ProductUnitResponse(Guid.NewGuid(), "10001", "piece", 1, 10, 9, true, true);
        var product = new PosProductResponse(Guid.NewGuid(), "Supplier", "SKU", unit.Barcode, "Product",
            "piece", 10, 9, 2, 0, [unit], unit);
        var fuel = new FuelProductResponse(Guid.NewGuid(), "Diesel", 1, true, 80m,
            DateTime.UtcNow, Guid.NewGuid(), DateTime.UtcNow, Guid.NewGuid(), DateTime.UtcNow);
        var firstLookup = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scans = 0;
        var handler = new AsyncStubHttpMessageHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/login")) return Task.FromResult(Json(Tokens("access", "refresh")));
            if (path.EndsWith("/by-barcode/missing"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            if (path.Contains("/by-barcode/"))
                return ++scans == 1 ? firstLookup.Task : Task.FromResult(Json(product));
            return Task.FromResult(path switch
            {
                "/api/products/pos" => Json(new PagedResponse<PosProductResponse>([product], 1, 200, 1)),
                "/api/fuels" => Json(new FuelProductPageResponse([fuel], 1, 100, 1)),
                "/api/customers" => Json(new CustomerPageResponse([], 1, 100, 0)),
                "/api/customer-account-charges" => Json(new CustomerAccountChargePageResponse([], 1, 20, 0)),
                _ => throw new InvalidOperationException(path)
            });
        });
        var auth = new AuthApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://test/") }, new AuthSession());
        await auth.LoginAsync("cashier", "password");
        var viewModel = new CustomerAccountChargesViewModel(new StoreApiClient(auth), new TestNotificationService(), canManageCharges: false);

        viewModel.AddLineCommand.Execute(null);
        Assert.IsEmpty(viewModel.Lines);
        viewModel.ScannerText = "10001";
        var first = viewModel.ScanBarcodeCommand.ExecuteAsync(null);
        Assert.AreEqual("", viewModel.ScannerText);
        viewModel.ScannerText = "10001";
        var second = viewModel.ScanBarcodeCommand.ExecuteAsync(null);
        Assert.AreEqual(1, scans);
        firstLookup.SetResult(Json(product));
        await Task.WhenAll(first, second);

        Assert.AreEqual(2m, viewModel.Lines.Single().Quantity);
        Assert.IsTrue(viewModel.Lines.Single().IsRecentlyScanned);
        viewModel.ScannerText = "missing";
        await viewModel.ScanBarcodeCommand.ExecuteAsync(null);
        Assert.IsTrue(viewModel.ShowProductSearchFallback);
        Assert.AreEqual("", viewModel.ScannerText);

        viewModel.ScannerText = "10001";
        await viewModel.ScanBarcodeCommand.ExecuteAsync(null);
        Assert.AreEqual(2m, viewModel.Lines.Single().Quantity);
        Assert.IsFalse(viewModel.ShowProductSearchFallback);
        StringAssert.Contains(viewModel.StatusMessage, "Not enough Display stock");

        viewModel.SelectedFuel = fuel;
        viewModel.FuelLiters = 2.375m;
        viewModel.AddSelectedFuelCommand.Execute(null);
        Assert.IsFalse(viewModel.Lines.Any(line => line.FuelProductId == fuel.Id));
        viewModel.FuelLiters = 2.37m;
        viewModel.AddSelectedFuelCommand.Execute(null);
        viewModel.SelectedFuel = fuel;
        viewModel.FuelLiters = 0.13m;
        viewModel.AddSelectedFuelCommand.Execute(null);
        Assert.AreEqual(2.5m, viewModel.Lines.Single(line => line.FuelProductId == fuel.Id).Quantity);
        Assert.AreEqual(220m, viewModel.Subtotal);
    }

    [TestMethod]
    public async Task AccountChargeSaveCanOpenTheExactRecordInHistory()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-1", "Customer", null, null, null, null, true, 1, 0, null);
        var charge = new CustomerAccountChargeResponse(Guid.NewGuid(), "CCHG-000001", customer.Id, customer.AccountNumber,
            customer.Name, null, null, DateOnly.FromDateTime(StoreDateTime.StoreToday), "REF-1", null, 75m, ApiCustomerAccountChargeStatus.Posted,
            Guid.NewGuid(), "Admin", DateTime.UtcNow, null, null, null, null, [], 0, 75m, true);
        string? historyQuery = null;
        var (auth, _) = Client(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (uri.AbsolutePath.EndsWith("/vehicles")) return Json(Array.Empty<CustomerVehicleResponse>());
            if (uri.AbsolutePath == "/api/customer-account-charges")
            {
                historyQuery = uri.Query;
                return Json(new CustomerAccountChargePageResponse(
                    uri.Query.Contains($"search={charge.ChargeNumber}") ? [charge] : [], 1, 20, 1));
            }
            return uri.AbsolutePath switch
            {
                "/api/products/pos" => Json(new PagedResponse<PosProductResponse>([], 1, 200, 0)),
                "/api/fuels" => Json(new FuelProductPageResponse([], 1, 100, 0)),
                "/api/customers" => Json(new CustomerPageResponse([customer], 1, 100, 1)),
                _ when request.Method == HttpMethod.Post && uri.AbsolutePath.EndsWith("/account-charges") => Json(charge),
                _ => throw new InvalidOperationException(uri.AbsolutePath)
            };
        });
        await auth.LoginAsync("admin", "password");
        var viewModel = new CustomerAccountChargesViewModel(new StoreApiClient(auth), new TestNotificationService());
        viewModel.SelectedCustomer = customer;
        viewModel.AddLineCommand.Execute(null);
        var line = viewModel.Lines.Single();
        line.Particular = "Delivery";
        line.Unit = "Job";
        line.UnitPrice = 75m;
        await viewModel.SaveCommand.ExecuteAsync(null);

        Assert.IsTrue(viewModel.HasSavedCharge);
        StringAssert.Contains(viewModel.StatusMessage, "Charge saved · CCHG-000001 · ₱75.00");
        await viewModel.ViewSavedChargeAsync();
        StringAssert.Contains(historyQuery!, "search=CCHG-000001");
        Assert.AreEqual(charge.Id, viewModel.SelectedCharge?.Id);

        await viewModel.ClearHistoryFilterCommand.ExecuteAsync(null);
        Assert.IsFalse(viewModel.HasHistoryFilter);
        Assert.IsNull(viewModel.SelectedCharge);
    }

    [TestMethod]
    public async Task PosScannerUsesSelectedPackageAndEnforcesBasePieceDisplayLimit()
    {
        var productId = Guid.NewGuid();
        var piece = new ProductUnitResponse(productId, "0001", "piece", 1, 10, 9, true, true);
        var package = new ProductUnitResponse(Guid.NewGuid(), "0003", "3-pack", 3, 27, 25, false, true);
        var catalogProduct = new PosProductResponse(
            productId, "Supplier", "SKU", "0001", "Product", "piece", 10, 9, 5, 1, [piece, package], null);
        var scannedProduct = catalogProduct with { SelectedUnit = package };
        var (auth, _) = Client(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (path.EndsWith("/pos")) return Json(new PagedResponse<PosProductResponse>([catalogProduct], 1, 200, 1));
            if (path.Contains("/by-barcode/")) return Json(scannedProduct);
            throw new InvalidOperationException(path);
        });
        await auth.LoginAsync("cashier", "password");
        var viewModel = new SalesViewModel(new StoreApiClient(auth), new TestNotificationService());
        while (viewModel.IsBusy) await Task.Delay(5);
        Assert.AreEqual(catalogProduct.Id, viewModel.FilteredProducts.Single().Id);

        viewModel.ScannerText = "0003";
        await viewModel.ScanBarcodeAsync();

        Assert.AreEqual(1, viewModel.Cart.Count);
        Assert.AreEqual(3, viewModel.Cart[0].BasePieceQuantity);
        Assert.AreEqual(27m, viewModel.Cart[0].UnitPrice);

        viewModel.AddProductCommand.Execute(catalogProduct);

        Assert.AreEqual(2, viewModel.Cart.Count);
        Assert.AreEqual(4, viewModel.Cart.Sum(line => line.BasePieceQuantity));
        Assert.AreEqual(37m, viewModel.Cart.Sum(line => line.Amount));

        viewModel.ScannerText = "0003";
        await viewModel.ScanBarcodeAsync();

        Assert.AreEqual(1, viewModel.Cart[0].Count);
        StringAssert.Contains(viewModel.StatusMessage, "5 base pieces");
    }

    [TestMethod]
    public void PackageSuggestionTracksConversionUntilPriceIsOverridden()
    {
        var package = new ProductPackageDraft(10, 8);

        package.PiecesPerUnit = 24;
        Assert.AreEqual(240m, package.RegularPrice);
        Assert.AreEqual(192m, package.EmployeePrice);

        package.RegularPrice = 220;
        package.PiecesPerUnit = 12;

        Assert.AreEqual(220m, package.RegularPrice);
        Assert.AreEqual(96m, package.EmployeePrice);
    }

    [TestMethod]
    public async Task StockCountSerializesLocationAndPreservesExpectedVersion()
    {
        string? body = null;
        var (auth, _) = Client(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login")) return Json(Tokens("access", "refresh"));
            if (request.RequestUri.AbsolutePath.EndsWith("/stock-counts"))
            {
                body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return Json(new StockCountResponse(
                    Guid.NewGuid(), Guid.NewGuid(), ApiInventoryStockLocation.Bodega,
                    100, 75, -25, 0, 75, 8, DateTime.UtcNow));
            }
            throw new InvalidOperationException(request.RequestUri.ToString());
        });
        await auth.LoginAsync("inventory", "password");
        var productId = Guid.NewGuid();

        await new StoreApiClient(auth).RecordStockCountAsync(new RecordStockCountRequest(
            productId, ApiInventoryStockLocation.Bodega, 75, 7, "Count"));

        Assert.IsNotNull(body);
        StringAssert.Contains(body, "\"location\":\"Bodega\"");
        StringAssert.Contains(body, "\"expectedProductVersion\":7");
    }

    private static (AuthApiClient Auth, AuthSession Session) Client(Func<HttpRequestMessage, HttpResponseMessage> factory)
    {
        var session = new AuthSession();
        return (new AuthApiClient(new HttpClient(new StubHttpMessageHandler(factory)) { BaseAddress = new Uri("https://test/") }, session), session);
    }

    private static TokenResponse Tokens(string access, string refresh) => new(
        access, DateTime.UtcNow.AddMinutes(10), refresh, DateTime.UtcNow.AddDays(1),
        new AuthenticatedUser(Guid.NewGuid(), "user", "User", ["Admin"], false));

    private static SaleResponse SaleResponse() => new(
        Guid.NewGuid(), "SALE-1", Guid.NewGuid(), ApiCustomerType.Employee, ApiPaymentMethod.GCash, 20, 20,
        DateTime.UtcNow, Guid.NewGuid(), false, []);

    private static PosProductResponse PosProduct()
    {
        var productId = Guid.NewGuid();
        var unit = new ProductUnitResponse(productId, "0000123", "piece", 1, 10, 9, true, true);
        return new PosProductResponse(productId, "Supplier", "SKU", "0000123", "Product", "piece", 10, 9, 5, 1, [unit], unit);
    }

    private static ProductResponse CatalogProduct()
    {
        var productId = Guid.NewGuid();
        return new ProductResponse(
            productId, Guid.NewGuid(), "Supplier", ApiInventoryItemType.Merchandise,
            "SKU", "0001", "Product", "Category", "piece", 8, 10, 9,
            2, 3, 5, 4, 2, 3, 5, false, false, 0, 7, true,
            [
                new ProductUnitResponse(productId, "0001", "piece", 1, 10, 9, true, true),
                new ProductUnitResponse(Guid.NewGuid(), "0012", "Case", 12, 110, 100, false, true)
            ]);
    }

    private static DashboardResponse Dashboard() => new(125.50m, 2, 7, 8, [InventoryProduct()], [ReportSale()]);

    private static SalesReportResponse SalesReport() => new(
        new SalesReportSummaryResponse(500, 125.50m, 2, 3),
        [new TopProductResponse(Guid.NewGuid(), "SKU", "Product", 3, 125.50m)],
        [ReportSale()],
        [ReportSale()]);

    private static InventoryReportResponse InventoryReport() => new(
        new InventoryReportSummaryResponse(1, 150, 7, 8, 15, 1, 0, 0),
        [InventoryProduct()]);

    private static OrderReportResponse OrderReport() => new(
        new OrderReportSummaryResponse(1, 1, 4),
        [new SupplierOrderResponse(Guid.NewGuid(), "Supplier", 1, 4,
            [new OrderProductResponse(Guid.NewGuid(), "SKU", "Product", 7, 8, 15, 5, 10, "Warning", 4)])]);

    private static EmployeePurchaseReportResponse EmployeePurchaseReport() =>
        new(new EmployeePurchaseSummaryResponse(0, 0, 0, 0), []);

    private static InventoryReportProductResponse InventoryProduct() => new(
        Guid.NewGuid(), Guid.NewGuid(), "Supplier", ApiInventoryItemType.Merchandise, "SKU", "Product", "Category", "piece",
        5, 10, 9, 7, 8, 15, 5, 4, 10, 4, "Warning", 4, "Warning", true);

    private static ReportSaleResponse ReportSale() => new(
        Guid.NewGuid(), "SALE-1", ApiCustomerType.Regular, ApiPaymentMethod.Cash, 125.50m, 125.50m,
        new DateTime(2025, 8, 26, 0, 0, 0, DateTimeKind.Utc), Guid.NewGuid(), "Cashier",
        [new ReportSaleLineResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU", "Product", "piece", null, 1, 3, 3, 10, 30)]);

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
}
