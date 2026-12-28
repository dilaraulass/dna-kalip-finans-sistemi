using DnaKalip.Api.Data;
using DnaKalip.Api.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

internal static class ProjectFoundationChecks
{
    internal static async Task VerifyAsync(DnaKalipDbContext db, Action<bool, string> check)
    {
        check(await db.ProjectTypes.AnyAsync(t => t.Name == "MAP0") &&
            await db.OperationTypes.CountAsync() == 10, "Project catalogs are seeded");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var customer = new Company { Name = "Project schema test" };
        var project = new Project
        {
            WorkOrderNumber = "TEST-26030",
            CustomerId = customer.Id,
            ProjectTypeId = 1,
            References = [new() { ReferenceNumber = "TEST-REF" }],
            Molds = [new() { Number = 1, Operations = [new() { Number = 10, OperationTypeId = 1 }],
                Suppliers = [new() { IsInHouse = true }] }],
        };
        db.Companies.Add(customer);
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        check(project.Version.Length > 0 && await db.ProjectMoldSuppliers.AnyAsync(s => s.IsInHouse && s.CompanyId == null),
            "Project graph persists with row version and in-house supplier");

        db.Projects.Add(new Project
        {
            WorkOrderNumber = project.WorkOrderNumber,
            CustomerId = customer.Id,
            ProjectTypeId = 1,
        });
        var duplicateRejected = false;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            duplicateRejected = true;
        }
        check(duplicateRejected, "SQL Server rejects duplicate project work orders");
        await transaction.RollbackAsync();
        db.ChangeTracker.Clear();
    }
}
