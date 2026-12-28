using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal static class ProjectFinanceSummary
{
    private sealed record Source(Guid Id, string? Number, string? Company, string? Type,
        DateOnly? Date, decimal Amount, string Currency, string? RateType = null, decimal? FixedRate = null,
        Guid? CompanyId = null, string? CostKind = null, Guid? SupplierContractId = null, Guid? ProjectId = null);
    private sealed record Line(Guid Id, string? Number, string? Company, string? Type,
        DateOnly? Date, decimal Amount, string Currency, decimal? AmountTry, decimal? RateToTry,
        DateOnly? RateDate, string? RateSource, string? CostKind = null, string? SupplierContractNumber = null);

    internal static async Task<IResult> ReadAsync(Guid id, DnaKalipDbContext db, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().Where(p => p.Id == id)
            .Select(p => new { p.Id, p.WorkOrderNumber, p.Version }).SingleOrDefaultAsync(ct);
        if (project is null) return Results.NotFound();
        var totals = (await ReadManyAsync([id], db, ct))[id];
        return Results.Ok(new
        {
            project.Id, project.WorkOrderNumber, project.Version, currency = "TRY",
            totals.CustomerContracts, totals.SupplierContracts, totals.ExpenseInvoices,
            totals.ContractMargin, totals.InvoiceCostDifference, totals.NeedsClassification,
            totals.IndependentExpenses, totals.ProjectedProfit, totals.MissingRates,
            hasUnclassifiedOverlap = totals.NeedsClassification > 0,
        });
    }

    internal sealed record Totals(Group CustomerContracts, Group SupplierContracts, Group ExpenseInvoices,
        decimal? ContractMargin, decimal? InvoiceCostDifference, int NeedsClassification,
        decimal? IndependentExpenses, decimal? ProjectedProfit, int MissingRates);
    internal sealed record Group(decimal? Total, decimal? AutomaticTotal, string? OverrideReason, object Lines);

    internal static async Task<Dictionary<Guid, Totals>> ReadManyAsync(Guid[] ids, DnaKalipDbContext db, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var contracts = db.Contracts.AsNoTracking().Where(c => c.ProjectId.HasValue && ids.Contains(c.ProjectId.Value) && !c.IsArchived && c.WorkflowStatus == "active");
        var customer = await ReadContracts(contracts.Where(c => c.FinanceTab == FinanceTabs.Customer), ct);
        var supplier = await ReadContracts(contracts.Where(c => c.FinanceTab == FinanceTabs.Supplier), ct);
        var expenses = await db.ExpenseInvoices.AsNoTracking().Where(i => i.ProjectId.HasValue && ids.Contains(i.ProjectId.Value) && !i.IsArchived)
            .OrderBy(i => i.InvoiceDate).ThenBy(i => i.Id)
            .Select(i => new Source(i.Id, i.InvoiceNumber, i.Company == null ? null : i.Company.Name,
                i.ExpenseType == null ? i.InvoiceType : i.ExpenseType.Name, i.InvoiceDate, i.Amount, i.Currency,
                null, null, i.CompanyId, i.ProjectCostKind, i.SupplierContractId, i.ProjectId))
            .ToListAsync(ct);

        var dates = customer.Concat(supplier).Concat(expenses).Where(s => s.Date.HasValue)
            .Select(s => s.Date!.Value).ToList();
        var latestDate = dates.Count == 0 ? (DateOnly?)null : dates.Max();
        var rateLookup = (await db.ExchangeRates.AsNoTracking()
                .Where(r => latestDate != null && r.EffectiveDate <= latestDate)
                .OrderByDescending(r => r.EffectiveDate).ToListAsync(ct))
            .ToLookup(r => r.Currency, StringComparer.OrdinalIgnoreCase);
        var overrides = (await db.Set<ProjectFinanceOverride>().AsNoTracking().Where(o => ids.Contains(o.ProjectId))
            .ToListAsync(ct)).ToLookup(o => o.ProjectId);
        var customersByProject = customer.ToLookup(s => s.ProjectId);
        var suppliersByProject = supplier.ToLookup(s => s.ProjectId);
        var expensesByProject = expenses.ToLookup(s => s.ProjectId);

        Line ConvertLine(Source source)
        {
            var currency = source.Currency.Trim().ToUpperInvariant();
            if (currency is "TRY" or "TL")
                return new(source.Id, source.Number, source.Company, source.Type, source.Date,
                    source.Amount, "TRY", source.Amount, 1, null, null);
            var fixedRate = source.RateType?.Trim().ToLowerInvariant() is "fixed" or "sabit";
            var historical = !fixedRate && source.Date is { } date
                ? rateLookup[currency].FirstOrDefault(r => r.EffectiveDate <= date)
                : null;
            var rate = fixedRate ? source.FixedRate : historical?.RateToTry;
            return new(source.Id, source.Number, source.Company, source.Type, source.Date, source.Amount, currency,
                rate > 0 ? Math.Round(source.Amount * rate.Value, 2, MidpointRounding.AwayFromZero) : null,
                rate > 0 ? rate : null, historical?.EffectiveDate, rate > 0 ? (fixedRate ? "fixed" : "historical") : null);
        }

        return ids.ToDictionary(id => id, id =>
        {
        var customerLines = customersByProject[id].Select(ConvertLine).ToArray();
        var supplierLines = suppliersByProject[id].Select(ConvertLine).ToArray();
        var supplierById = suppliersByProject[id].ToDictionary(s => s.Id);
        var expenseLines = expensesByProject[id].Select(source =>
        {
            var line = ConvertLine(source);
            if (source.CostKind == ProjectInvoiceCost.Independent)
                return line with { CostKind = ProjectInvoiceCost.Independent };
            if (source.CostKind == ProjectInvoiceCost.Included && source.SupplierContractId is Guid contractId &&
                supplierById.TryGetValue(contractId, out var contract) && source.CompanyId == contract.CompanyId)
                return line with { CostKind = ProjectInvoiceCost.Included, SupplierContractNumber = contract.Number };
            return line with { CostKind = source.CostKind == ProjectInvoiceCost.Included ? "invalid-contract" : "unclassified" };
        }).ToArray();
        Group WithOverride(string kind, Line[] lines)
        {
            var automatic = Total(lines);
            var manual = overrides[id].FirstOrDefault(o => o.Kind == kind);
            return new(manual?.AmountTry ?? automatic, automatic, manual?.Reason, lines);
        }
        var revenue = WithOverride("customer", customerLines);
        var commitments = WithOverride("supplier", supplierLines);
        var invoices = WithOverride("expenses", expenseLines);
        var independentLines = expenseLines.Where(l => l.CostKind == ProjectInvoiceCost.Independent).ToArray();
        // An aggregate invoice override cannot be split between included and independent expenses.
        var independentExpenses = invoices.OverrideReason is not null
            ? expenseLines.Any(l => l.CostKind == ProjectInvoiceCost.Included) ? null : invoices.Total
            : Total(independentLines);
        var needsClassification = expenseLines.Count(l => l.CostKind is "unclassified" or "invalid-contract");
        var hasRevenue = customerLines.Length > 0 || revenue.OverrideReason is not null;
        return new Totals(revenue, commitments, invoices,
            hasRevenue && (supplierLines.Length > 0 || commitments.OverrideReason is not null) ? revenue.Total - commitments.Total : null,
            hasRevenue && (expenseLines.Length > 0 || invoices.OverrideReason is not null) ? revenue.Total - invoices.Total : null,
            needsClassification, needsClassification == 0 ? independentExpenses : null,
            hasRevenue && needsClassification == 0 ? revenue.Total - commitments.Total - independentExpenses : null,
            customerLines.Concat(supplierLines).Concat(expenseLines).Count(l => l.AmountTry is null));
        });
    }

    private static Task<List<Source>> ReadContracts(IQueryable<Entities.Contract> query, CancellationToken ct) =>
        query.OrderBy(c => c.ContractDate).ThenBy(c => c.Id)
            .Select(c => new Source(c.Id, c.ContractNumber, c.Company == null ? null : c.Company.Name, c.ContractType,
                c.ContractDate, c.TotalAmount, c.Currency, c.ExchangeRateType, c.FixedExchangeRate, c.CompanyId, null, null, c.ProjectId)).ToListAsync(ct);

    private static decimal? Total(Line[] lines) =>
        lines.Any(l => l.AmountTry is null) ? null : lines.Sum(l => l.AmountTry!.Value);
}
