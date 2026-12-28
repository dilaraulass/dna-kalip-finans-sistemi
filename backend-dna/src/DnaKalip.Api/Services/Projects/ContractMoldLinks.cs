using System.Security.Claims;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal static class ContractMoldLinks
{
    internal static IQueryable<ProjectMoldSupplier> Eligible(DnaKalipDbContext db, Guid projectId, Guid companyId) =>
        db.Set<ProjectMoldSupplier>().AsNoTracking()
            .Where(s => s.Mold.ProjectId == projectId && s.CompanyId == companyId && !s.IsInHouse);

    internal static async Task<IResult?> ApplyAsync(DnaKalipDbContext db, Contract contract, ClaimsPrincipal user,
        IReadOnlyList<Guid>? requested, Guid? projectId, Guid? companyId, string financeTab, CancellationToken ct)
    {
        var old = contract.MoldCoverage.Select(l => l.ProjectMoldSupplierId).ToHashSet();
        var next = requested?.ToHashSet() ?? old;
        if (requested is not null && (requested.Count > 50 || next.Count != requested.Count || next.Contains(Guid.Empty)))
            return Invalid("Geçerli ve birbirinden farklı kalıplar seçin.");
        if (!old.SetEquals(next) && !user.Has(Permissions.ProjectsView)) return Results.Forbid();
        if (next.Count > 0 && (financeTab != FinanceTabs.Supplier || projectId is null || companyId is null ||
            await Eligible(db, projectId.Value, companyId.Value).CountAsync(s => next.Contains(s.Id), ct) != next.Count))
            return Invalid("Yalnızca seçilen projede sözleşmenin tedarikçisine atanmış kalıplar bağlanabilir.");

        foreach (var link in contract.MoldCoverage.Where(l => !next.Contains(l.ProjectMoldSupplierId)).ToList())
        {
            contract.MoldCoverage.Remove(link);
            db.Remove(link);
        }
        foreach (var id in next.Except(old))
        {
            var link = new ContractMoldCoverage { ContractId = contract.Id, ProjectMoldSupplierId = id };
            contract.MoldCoverage.Add(link);
            if (db.Entry(contract).State != EntityState.Detached) db.Add(link);
        }
        return null;
    }

    internal static bool IsAssignmentConflict(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 547 } sql &&
        sql.Message.Contains("FK_ContractMoldCoverage_SupplierAssignment", StringComparison.Ordinal);

    private static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]>
        { ["moldSupplierIds"] = [message] });
}
