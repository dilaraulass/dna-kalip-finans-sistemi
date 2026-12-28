using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal static class ProjectInvoiceCost
{
    internal const string Independent = "independent";
    internal const string Included = "contract";

    internal static IQueryable<Contract> SupplierContracts(DnaKalipDbContext db, Guid projectId) =>
        db.Contracts.AsNoTracking().Where(c => c.ProjectId == projectId && c.FinanceTab == FinanceTabs.Supplier &&
            c.WorkflowStatus == "active" && !c.IsArchived);

    internal static async Task<IResult?> ApplyAsync(DnaKalipDbContext db, ExpenseInvoice invoice, Guid? projectId,
        Guid? companyId, string? kind, Guid? contractId, bool canViewProjects, CancellationToken ct)
    {
        // Omitted fields preserve classification for existing clients and inline payment edits.
        if (kind is null && contractId is null)
        {
            if (invoice.ProjectId != projectId || invoice.CompanyId != companyId)
            {
                invoice.ProjectCostKind = null;
                invoice.SupplierContractId = null;
            }
            return null;
        }

        if (kind == "unclassified") kind = null;
        if (kind == invoice.ProjectCostKind && contractId == invoice.SupplierContractId &&
            projectId == invoice.ProjectId && companyId == invoice.CompanyId) return null;
        if (!canViewProjects) return Results.Forbid();
        if ((kind is not null && projectId is null) ||
            (kind is not (null or Independent or Included)) || (kind == Included) != contractId.HasValue)
            return Results.BadRequest(new { message = "Geçerli bir proje maliyet sınıfı ve gerekiyorsa tedarikçi sözleşmesi seçin." });

        if (contractId is Guid id && !await SupplierContracts(db, projectId!.Value)
                .AnyAsync(c => c.Id == id && c.CompanyId == companyId, ct))
            return Results.BadRequest(new { message = "Aynı projeye ve fatura firmasına ait aktif bir tedarikçi sözleşmesi seçin." });

        invoice.ProjectCostKind = kind;
        invoice.SupplierContractId = contractId;
        return null;
    }
}
