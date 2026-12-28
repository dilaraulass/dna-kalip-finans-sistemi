using DnaKalip.Api.Data;
using DnaKalip.Api.Dtos.Projects;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal static class ProjectMolds
{
    internal static IQueryable<Project> WithMolds(this IQueryable<Project> query) =>
        query.Include(p => p.Molds).ThenInclude(m => m.Operations)
            .Include(p => p.Molds).ThenInclude(m => m.Suppliers);

    internal static async Task ValidateAsync(IReadOnlyList<SaveMoldRequest?>? molds,
        DnaKalipDbContext db, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        if (molds is null) return;
        if (molds.Count > 50 || molds.Any(m => m is null || m.Number <= 0) ||
            molds.Select(m => m!.Number).Distinct().Count() != molds.Count)
        {
            errors["molds"] = ["En fazla 50 kalıp ekleyin. Kalıp numaraları pozitif ve birbirinden farklı olmalı."];
            return;
        }

        var types = new HashSet<int>();
        var companies = new HashSet<Guid>();
        var contractTypes = new HashSet<int>();
        foreach (var mold in molds.Select(m => m!))
        {
            var operations = mold.Operations ?? [];
            var suppliers = mold.Suppliers ?? [];
            if (mold.PlannedStartDate > mold.PlannedEndDate)
                errors[$"molds.{mold.Number}.dates"] = [$"Kalıp {mold.Number}: Planlanan bitiş, başlangıçtan önce olamaz."];
            if (operations.Count > 50 || operations.Any(o => o is null || o.Number <= 0 || o.OperationTypeId <= 0) ||
                operations.Select(o => o!.Number).Distinct().Count() != operations.Count)
                errors[$"molds.{mold.Number}.operations"] = [$"Kalıp {mold.Number}: En fazla 50 operasyon, benzersiz pozitif OP numarası ve geçerli operasyon türü girin."];
            else
                foreach (var operation in operations) types.Add(operation!.OperationTypeId);
            if (suppliers.Count > 50 || suppliers.Any(s => s is null || s.IsInHouse == s.CompanyId.HasValue || s.CompanyId == Guid.Empty) ||
                suppliers.Select(s => s!.CompanyId).Distinct().Count() != suppliers.Count)
                errors[$"molds.{mold.Number}.suppliers"] = [$"Kalıp {mold.Number}: En fazla 50 atama ekleyin. DNA iç üretimi veya bir firma seçin, aynı atamayı tekrarlamayın."];
            else
                foreach (var supplier in suppliers)
                {
                    if (supplier!.CompanyId is Guid id) companies.Add(id);
                    if (supplier.ContractTypeId is int type && type != 0) contractTypes.Add(type);
                }
        }

        if (errors.Count > 0) return;
        if (types.Count > 0 && await db.OperationTypes.CountAsync(t => types.Contains(t.Id), ct) != types.Count)
            errors["operationTypes"] = ["Geçerli operasyon türleri seçin."];
        if (companies.Count > 0 && await db.Companies.CountAsync(c => companies.Contains(c.Id), ct) != companies.Count)
            errors["supplierIds"] = ["Geçerli tedarikçi firmalar seçin."];
        if (contractTypes.Count > 0 && await db.ProjectTypes.CountAsync(t => contractTypes.Contains(t.Id), ct) != contractTypes.Count)
            errors["supplierContractTypes"] = ["Geçerli tedarikçi sözleşme türleri seçin."];
    }

    internal static void Apply(Project project, IReadOnlyList<SaveMoldRequest?>? molds, DnaKalipDbContext db)
    {
        if (molds is null) return; // Clients that only edit project headers preserve the existing molds.
        var tracked = db.Entry(project).State != EntityState.Detached;
        var inputs = molds.Select(m => m!).ToDictionary(m => m.Number);
        RemoveMissing(project.Molds, m => inputs.ContainsKey(m.Number), db);
        var existing = project.Molds.ToDictionary(m => m.Number);
        foreach (var input in inputs.Values)
        {
            if (!existing.TryGetValue(input.Number, out var mold))
            {
                mold = new ProjectMold { Number = input.Number, ProjectId = project.Id };
                project.Molds.Add(mold);
                if (tracked) db.ProjectMolds.Add(mold);
            }
            mold.PlannedStartDate = input.PlannedStartDate;
            mold.PlannedEndDate = input.PlannedEndDate;
            mold.ActualStartDate = input.ActualStartDate;

            var operations = (input.Operations ?? []).Select(o => o!).ToDictionary(o => o.Number);
            RemoveMissing(mold.Operations, o => operations.ContainsKey(o.Number), db);
            var existingOperations = mold.Operations.ToDictionary(o => o.Number);
            foreach (var op in operations.Values)
            {
                if (!existingOperations.TryGetValue(op.Number, out var operation))
                {
                    operation = new ProjectMoldOperation { ProjectMoldId = mold.Id, Number = op.Number };
                    mold.Operations.Add(operation);
                    if (tracked) db.ProjectMoldOperations.Add(operation);
                }
                operation.OperationTypeId = op.OperationTypeId;
            }

            var suppliers = (input.Suppliers ?? []).Select(s => s!).ToList();
            var supplierIds = suppliers.Select(s => s.CompanyId).ToHashSet();
            RemoveMissing(mold.Suppliers, s => supplierIds.Contains(s.CompanyId), db);
            var existingSuppliers = mold.Suppliers.ToLookup(s => s.CompanyId);
            foreach (var supplier in suppliers)
            {
                var existingSupplier = existingSuppliers[supplier.CompanyId].FirstOrDefault();
                if (existingSupplier is not null)
                {
                    if (supplier.ContractTypeId.HasValue) existingSupplier.ContractTypeId = supplier.ContractTypeId == 0 ? null : supplier.ContractTypeId;
                    continue;
                }
                var assignment = new ProjectMoldSupplier
                {
                    ProjectMoldId = mold.Id, CompanyId = supplier.CompanyId, IsInHouse = supplier.IsInHouse,
                    ContractTypeId = supplier.ContractTypeId == 0 ? null : supplier.ContractTypeId,
                };
                mold.Suppliers.Add(assignment);
                if (tracked) db.ProjectMoldSuppliers.Add(assignment);
            }
        }
    }

    private static void RemoveMissing<T>(ICollection<T> items, Func<T, bool> keep, DnaKalipDbContext db) where T : class
    {
        foreach (var item in items.Where(i => !keep(i)).ToList())
        {
            items.Remove(item);
            db.Remove(item);
        }
    }
}
