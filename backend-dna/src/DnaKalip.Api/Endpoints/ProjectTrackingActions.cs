using System.Security.Claims;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using DnaKalip.Api.Services.Contracts;
using DnaKalip.Api.Services.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Endpoints;

internal static class ProjectTrackingActions
{
    internal sealed record TypeRequest(string? Name);
    internal sealed record DatesRequest(DateOnly? PlannedStartDate, DateOnly? PlannedFirstSampleDate, DateOnly? PlannedEndDate,
        DateOnly? ActualStartDate, DateOnly? ActualFirstSampleDate, DateOnly? ActualEndDate, string? Version);

    internal static void MapProjectTrackingActions(this RouteGroupBuilder group)
    {
        group.MapPost("/types", async (TypeRequest request, ClaimsPrincipal actor, AccessService audit,
            DnaKalipDbContext db, CancellationToken ct) =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100 || name.Any(char.IsControl))
                return Results.BadRequest(new { message = "En fazla 100 karakterlik geçerli bir proje türü girin." });
            var type = new ProjectType { Name = name };
            db.ProjectTypes.Add(type);
            audit.Audit(actor, "project-type.create", Guid.Empty, new { name });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 } sql &&
                sql.Message.Contains("IX_ProjectTypes_Name", StringComparison.Ordinal))
            { return Results.Conflict(new { message = "Bu proje türü zaten kayıtlı." }); }
            return Results.Json(new { type.Id, type.Name }, statusCode: StatusCodes.Status201Created);
        }).RequireAuthorization(Permissions.ProjectsEdit);

        group.MapPatch("/{id:guid}/dates", async (Guid id, DatesRequest request, ClaimsPrincipal actor,
            AccessService audit, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            if (!ValidOrder(request.PlannedStartDate, request.PlannedFirstSampleDate, request.PlannedEndDate) ||
                !ValidOrder(request.ActualStartDate, request.ActualFirstSampleDate, request.ActualEndDate))
                return Results.BadRequest(new { message = "Tarihler başlangıç, ilk numune ve bitiş sırasına uymalı." });
            if (string.IsNullOrEmpty(request.Version)) return Results.BadRequest(new { message = "Kayıt sürümü gerekli." });
            if (request.Version != Convert.ToBase64String(project.Version))
                return Results.Conflict(new { message = "Proje değişti. Listeyi yenileyip tekrar deneyin." });
            project.PlannedStartDate = request.PlannedStartDate;
            project.PlannedFirstSampleDate = request.PlannedFirstSampleDate;
            project.PlannedEndDate = request.PlannedEndDate;
            project.ActualStartDate = request.ActualStartDate;
            project.ActualFirstSampleDate = request.ActualFirstSampleDate;
            project.ActualEndDate = request.ActualEndDate;
            project.UpdatedAt = DateTimeOffset.UtcNow;
            db.Entry(project).Property(p => p.UpdatedAt).IsModified = true;
            audit.Audit(actor, "project.dates", project.Id, new { request.PlannedStartDate, request.PlannedFirstSampleDate,
                request.PlannedEndDate, request.ActualStartDate, request.ActualFirstSampleDate, request.ActualEndDate },
                workOrderNumber: project.WorkOrderNumber);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Permissions.ProjectsEdit);

        group.MapGet("/{id:guid}/start-date-suggestion", async (Guid id, ClaimsPrincipal actor, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var contract = await db.Contracts.AsNoTracking().VisibleTo(actor)
                .Where(c => c.ProjectId == id && c.FinanceTab == FinanceTabs.Customer && !c.IsArchived &&
                    c.WorkflowStatus == "active" && c.ContractDate.HasValue)
                .OrderBy(c => c.ContractDate).ThenBy(c => c.ContractNumber)
                .Select(c => new { Date = c.ContractDate, c.ContractNumber }).FirstOrDefaultAsync(ct);
            return contract is null ? Results.NotFound(new { message = "Tarihi olan aktif müşteri sözleşmesi bulunamadı." }) : Results.Ok(contract);
        }).RequireAuthorization(Permissions.ContractsView, Permissions.ProjectsEdit);
    }

    private static bool ValidOrder(DateOnly? start, DateOnly? sample, DateOnly? end) =>
        !(start > sample || sample > end || start > end);
}
