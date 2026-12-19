using AvaloniaApp.Services;
using ClosedXML.Excel;
using QuestPDF.Infrastructure;
using QuestSettings = QuestPDF.Settings;

namespace AvaloniaApp.Tests;

[TestClass]
public sealed class ReportExportServiceTests
{
    [TestMethod]
    public void CustomerStatementExcelUsesSavedTotalsAndPaymentReference()
    {
        var customer = new CustomerResponse(Guid.NewGuid(), "ACCT-001", "Maria Santos", null, null, null, null,
            true, 1, 270, null);
        var date = new DateOnly(2026, 10, 31);
        var time = new DateTime(2026, 10, 31, 5, 0, 0, DateTimeKind.Utc);
        var statement = new CustomerStatementResponse(customer, date.AddDays(-30), date, time, 200, 120, 50, 270,
            [new(ApiCustomerStatementSourceType.ManualCharge, Guid.NewGuid(), Guid.NewGuid(), time,
                 "Oil", "REF-001", null, 2, "Bottle", 70, 20, 120)],
            [new(Guid.NewGuid(), "CPAY-1", customer.Id, 50, ApiCustomerPaymentMethod.Check, null, null,
                "Bank", "CHK-001", null, Guid.NewGuid(), "Cashier", null, time)]);
        using var output = new MemoryStream();
        ReportExportService.ExportCustomerStatementExcel(statement, output);
        output.Position = 0;
        using var workbook = new XLWorkbook(output);
        Assert.AreEqual(270d, workbook.Worksheet("Summary").Cell("B7").GetDouble());
        Assert.AreEqual(20d, workbook.Worksheet("Summary").Cell("B8").GetDouble());
        Assert.AreEqual(20d, workbook.Worksheet("Charges").Cell("H2").GetDouble());
        Assert.AreEqual(2d, workbook.Worksheet("Charges").Cell("E2").GetDouble());
        Assert.AreEqual("#,##0.00", workbook.Worksheet("Charges").Cell("E2").Style.NumberFormat.Format);
        Assert.AreEqual(120d, workbook.Worksheet("Charges").Cell("I2").GetDouble());
        Assert.AreEqual("CHK-001", workbook.Worksheet("Payments").Cell("D2").GetString());
        Assert.AreEqual(50d, workbook.Worksheet("Payments").Cell("E2").GetDouble());
        foreach (var sheet in new[] { "Charges", "Payments" })
        {
            var timestamp = workbook.Worksheet(sheet).Cell("A2");
            Assert.AreEqual(new DateTime(2026, 10, 31, 13, 0, 0), timestamp.GetDateTime());
            Assert.AreEqual(StoreDateTime.ExcelTimestampFormat, timestamp.Style.DateFormat.Format);
        }
    }

    [TestMethod]
    public void ExcelExportUsesApiReportSnapshot()
    {
        using var output = new MemoryStream();

        ReportExportService.ExportExcel(Snapshot(), output);

        output.Position = 0;
        using var workbook = new XLWorkbook(output);
        CollectionAssert.AreEqual(
            new[] { "Summary", "Sales", "Inventory", "Orders", "Employee Purchases" },
            workbook.Worksheets.Select(sheet => sheet.Name).ToArray());
        Assert.AreEqual("SALE-1", workbook.Worksheet("Sales").Cell("A2").GetString());
        Assert.AreEqual("Cash", workbook.Worksheet("Sales").Cell("D2").GetString());
        CollectionAssert.AreEqual(
            new[] { "Sale #", "Date & time", "Sale type", "Payment method", "SKU", "Product / unit", "Price", "Quantity", "Amount" },
            Enumerable.Range(1, 9).Select(column => workbook.Worksheet("Sales").Cell(1, column).GetString()).ToArray());
        Assert.AreEqual("Regular", workbook.Worksheet("Sales").Cell("C2").GetString());
        Assert.AreEqual("Product (piece)", workbook.Worksheet("Sales").Cell("F2").GetString());
        Assert.AreEqual(12.5d, workbook.Worksheet("Sales").Cell("G2").GetDouble());
        Assert.AreEqual(2d, workbook.Worksheet("Sales").Cell("H2").GetDouble());
        Assert.AreEqual(25d, workbook.Worksheet("Sales").Cell("I2").GetDouble());
        Assert.AreEqual("SKU-1", workbook.Worksheet("Inventory").Cell("A2").GetString());
        Assert.AreEqual("Supplier A", workbook.Worksheet("Orders").Cell("A2").GetString());
        Assert.AreEqual("EMP-000001 · Employee One", workbook.Worksheet("Employee Purchases").Cell("A2").GetString());
        Assert.AreEqual(new DateTime(2026, 8, 27, 9, 0, 0), workbook.Worksheet("Sales").Cell("B2").GetDateTime());
        Assert.AreEqual(StoreDateTime.ExcelTimestampFormat, workbook.Worksheet("Sales").Cell("B2").Style.DateFormat.Format);
        Assert.AreEqual(new DateTime(2026, 8, 27, 9, 0, 0), workbook.Worksheet("Employee Purchases").Cell("C2").GetDateTime());
        Assert.AreEqual(StoreDateTime.ExcelTimestampFormat, workbook.Worksheet("Employee Purchases").Cell("C2").Style.DateFormat.Format);
    }

    [TestMethod]
    public void PdfExportUsesApiReportSnapshot()
    {
        QuestSettings.License = LicenseType.Community;
        using var output = new MemoryStream();

        ReportExportService.ExportPdf(Snapshot(), output);

        Assert.IsTrue(output.Length > 0);
        CollectionAssert.AreEqual("%PDF"u8.ToArray(), output.ToArray()[..4]);
    }

    [TestMethod]
    public void SalesAccountabilityExcelContainsMatrixAndDailySection()
    {
        using var output = new MemoryStream();

        ReportExportService.ExportSalesAccountabilityExcel(AccountabilityReport(), output);

        output.Position = 0;
        using var workbook = new XLWorkbook(output);
        var sheet = workbook.Worksheet("Aug 27");
        Assert.AreEqual("Drinks", sheet.Cell("A6").GetString());
        Assert.AreEqual(120d, sheet.Cell("B6").Value.GetNumber());
        Assert.AreEqual(30d, sheet.Cell("C6").Value.GetNumber());
        Assert.IsTrue(sheet.CellsUsed().Any(cell => cell.GetString() == "Cash debt repayments"));
        Assert.IsFalse(sheet.CellsUsed().Any(cell => cell.GetString() is "Cash remitted" or "Cashier One"));
    }

    [TestMethod]
    public void SalesAccountabilityPdfContainsDocument()
    {
        QuestSettings.License = LicenseType.Community;
        using var output = new MemoryStream();

        ReportExportService.ExportSalesAccountabilityPdf(AccountabilityReport(), output);

        Assert.IsTrue(output.Length > 0);
        CollectionAssert.AreEqual("%PDF"u8.ToArray(), output.ToArray()[..4]);
    }

    [TestMethod]
    public void SalesAccountabilityExcelSupportsMultipleDates()
    {
        using var output = new MemoryStream();
        var report = AccountabilityReport() with
        {
            ToDateExclusive = new DateOnly(2026, 8, 29),
            Dates = [new DateOnly(2026, 8, 27), new DateOnly(2026, 8, 28)]
        };

        ReportExportService.ExportSalesAccountabilityExcel(report, output);

        output.Position = 0;
        using var workbook = new XLWorkbook(output);
        Assert.IsNotNull(workbook.Worksheet("Aug 27-Aug 28"));
        Assert.AreEqual("Aug 27, 2026", workbook.Worksheet("Aug 27-Aug 28").Cell("B4").GetDateTime().ToString("MMM d, yyyy"));
    }

    private static SalesAccountabilityReportResponse AccountabilityReport()
    {
        var date = new DateOnly(2026, 8, 27);
        return new(
            date,
            date.AddDays(1),
            [date],
            ["Drinks", "Other"],
            [new(date, "Drinks", 120m, 30m)],
            [new(date, 150m, 120m, 20m, 10m, 5m, 115m, 115m, 115m, 0m, ["Cashier One"])],
            true,
            1);
    }

    private static ApiReportSnapshot Snapshot()
    {
        var productId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var supplierId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var sale = new ReportSaleResponse(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            "SALE-1",
            ApiCustomerType.Regular,
            ApiPaymentMethod.Cash,
            25m,
            25m,
            new DateTime(2026, 8, 27, 1, 0, 0, DateTimeKind.Utc),
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            "Cashier",
            [new ReportSaleLineResponse(
                Guid.Parse("55555555-5555-5555-5555-555555555555"), productId,
                Guid.Parse("66666666-6666-6666-6666-666666666666"), "SKU-1", "Product", "piece", null,
                1, 2, 2, 12.5m, 25m)]);
        var inventoryProduct = new InventoryReportProductResponse(
            productId, supplierId, "Supplier A", ApiInventoryItemType.Merchandise, "SKU-1", "Product",
            "General", "piece", 8m, 12.5m, 10m, 2, 3, 5, 2, 10, 4, 6, "Critical", 10,
            "Low stock", true);
        var orderProduct = new OrderProductResponse(
            productId, "SKU-1", "Product", 2, 3, 5, 2, 4, "Critical", 10);

        return new ApiReportSnapshot(
            new SalesReportResponse(
                new SalesReportSummaryResponse(25m, 25m, 1, 2),
                [new TopProductResponse(productId, "SKU-1", "Product", 2, 25m)],
                [sale],
                [sale]),
            new InventoryReportResponse(
                new InventoryReportSummaryResponse(1, 62.5m, 2, 3, 5, 1, 0, 0),
                [inventoryProduct]),
            new OrderReportResponse(
                new OrderReportSummaryResponse(1, 1, 10),
                [new SupplierOrderResponse(supplierId, "Supplier A", 1, 10, [orderProduct])]),
            new EmployeePurchaseReportResponse(
                new EmployeePurchaseSummaryResponse(25m, 0m, 1, 1),
                [new EmployeePurchaseLineResponse(
                    sale.Id, sale.SaleNumber, sale.SoldAtUtc, Guid.NewGuid(), "EMP-000001", "Employee One",
                    productId, "SKU-1", "Product", "piece", 2, 2, 12.5m, 25m, 25m)]));
    }
}
