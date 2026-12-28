using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DnaKalip.Api.Data;
using DnaKalip.Api.Entities;

internal static class ProjectFinanceChecks
{
    internal static async Task VerifyAsync(DnaKalipDbContext db, HttpClient admin, HttpClient accounting,
        Guid projectId, Guid companyId, string csrfToken, Action<bool, string> check)
    {
        var date = new DateOnly(2026, 12, 10);
        Contract Contract(string number, string tab, decimal amount, string currency = "TRY", Guid? link = null,
            bool archived = false, string? rateType = null, decimal? fixedRate = null) => new()
        {
            ContractNumber = number, FinanceTab = tab, TotalAmount = amount, Currency = currency, ProjectId = link,
            CompanyId = companyId, WorkOrderNumber = "PRJ-26031", ContractDate = date, IsArchived = archived,
            ExchangeRateType = rateType, FixedExchangeRate = fixedRate,
        };
        var supplierContract = Contract("FIN-SUPPLIER", "tedarikci", 1600, link: projectId);
        db.Contracts.AddRange(
            Contract("FIN-CUSTOMER", "musteri", 100, "EUR", projectId, rateType: "sabit", fixedRate: 40),
            supplierContract,
            Contract("FIN-ARCHIVED", "tedarikci", 900, link: projectId, archived: true),
            Contract("FIN-UNLINKED", "musteri", 800));
        ExpenseInvoice Invoice(string number, string currency, decimal amount, Guid? link, bool archived = false) => new()
        {
            InvoiceNumber = number, Currency = currency, Amount = amount, ProjectId = link, CompanyId = companyId,
            InvoiceDate = date, IsArchived = archived, WorkOrderNumber = "PRJ-26031",
        };
        var invoice = Invoice("FIN-INVOICE", "EUR", 10, projectId);
        db.ExpenseInvoices.AddRange(invoice,
            Invoice("FIN-INVOICE-ARCHIVED", "TRY", 200, projectId, true),
            Invoice("FIN-INVOICE-UNLINKED", "TRY", 100, null));
        db.ExchangeRates.AddRange(
            new ExchangeRate { Currency = "EUR", RateToTry = 35, EffectiveDate = date.AddDays(-1) },
            new ExchangeRate { Currency = "EUR", RateToTry = 50, EffectiveDate = date.AddDays(1) });
        await db.SaveChangesAsync();
        var path = $"/api/projects/{projectId}/finance-summary";
        using var forbidden = await accounting.GetAsync(path);
        check(forbidden.StatusCode == HttpStatusCode.Forbidden, "Project finance requires both permissions");

        async Task<JsonNode> Read()
        {
            using var response = await admin.GetAsync(path);
            var body = await response.Content.ReadAsStringAsync();
            check(response.StatusCode == HttpStatusCode.OK, "Project finance summary loads");
            return JsonNode.Parse(body)!;
        }
        var summary = await Read();
        check(summary["customerContracts"]?["total"]?.GetValue<decimal>() == 4000 &&
            summary["supplierContracts"]?["total"]?.GetValue<decimal>() == 1600 &&
            summary["expenseInvoices"]?["total"]?.GetValue<decimal>() == 350,
            "Totals exclude draft, archived and work-order-only records and use correct FX");
        check(summary["expenseInvoices"]?["lines"]?[0]?["number"]?.GetValue<string>() == "FIN-INVOICE" &&
            summary["expenseInvoices"]?["lines"]?[0]?["rateDate"]?.GetValue<string>() == "2026-12-09",
            "Source details identify the invoice and the rate effective before its date");
        check(summary["contractMargin"]?.GetValue<decimal>() == 2400 &&
            summary["invoiceCostDifference"]?.GetValue<decimal>() == 3650 &&
            summary["hasUnclassifiedOverlap"]?.GetValue<bool>() == true && summary["projectedProfit"] is null,
            "Overlapping invoice and supplier costs are never added together for profit");

        var missingRate = Invoice("FIN-MISSING-RATE", "USD", 20, projectId);
        db.ExpenseInvoices.Add(missingRate);
        await db.SaveChangesAsync();
        summary = await Read();
        check(summary["missingRates"]?.GetValue<int>() == 1 && summary["expenseInvoices"]?["total"] is null &&
            summary["invoiceCostDifference"] is null && summary["contractMargin"]?.GetValue<decimal>() == 2400,
            "Missing FX blocks only affected totals and does not substitute a zero or partial sum");

        async Task<HttpStatusCode> Classify(ExpenseInvoice item, string? kind, Guid? contractId = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/expense-invoices/{item.Id}")
            {
                Content = JsonContent.Create(new { companyId, projectId, expenseTypeId = 1, item.Currency, item.Amount,
                    item.InvoiceDate, dueDays = 30, status = "pending", invoiceIssued = true, item.InvoiceNumber,
                    projectCostKind = kind, supplierContractId = contractId }),
            };
            request.Headers.Add("X-CSRF-TOKEN", csrfToken);
            using var response = await admin.SendAsync(request);
            return response.StatusCode;
        }
        check(await Classify(invoice, "contract", Guid.NewGuid()) == HttpStatusCode.BadRequest &&
            await Classify(invoice, "independent", supplierContract.Id) == HttpStatusCode.BadRequest,
            "Invalid or contradictory expense classifications are rejected");
        check(await Classify(invoice, "contract", supplierContract.Id) == HttpStatusCode.NoContent &&
            await Classify(missingRate, "independent") == HttpStatusCode.NoContent,
            "Invoice API saves included and independent classifications");
        check(await Classify(invoice, null) == HttpStatusCode.NoContent, "Legacy invoice update preserves classification");
        check((await Read())["projectedProfit"] is null, "Missing independent expense FX blocks profit");
        db.ExchangeRates.Add(new ExchangeRate { Currency = "USD", RateToTry = 30, EffectiveDate = date });
        await db.SaveChangesAsync();
        summary = await Read();
        check(summary["projectedProfit"]?.GetValue<decimal>() == 1800 &&
            summary["independentExpenses"]?.GetValue<decimal>() == 600 &&
            summary["expenseInvoices"]?["total"]?.GetValue<decimal>() == 950,
            "Projected profit deducts 1600 contract and 600 independent expense but not the included 350 invoice");
        supplierContract.IsArchived = true;
        await db.SaveChangesAsync();
        summary = await Read();
        check(summary["projectedProfit"] is null && summary["needsClassification"]?.GetValue<int>() == 1,
            "Archiving a linked contract blocks projected profit instead of hiding its cost");
    }
}
