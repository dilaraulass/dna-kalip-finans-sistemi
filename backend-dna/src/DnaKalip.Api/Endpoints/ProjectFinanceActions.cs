using System.Security.Claims;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using DnaKalip.Api.Services.Security;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Endpoints;

internal static class ProjectFinanceActions
{
    internal sealed record OverrideRequest(decimal? AmountTry, string? Reason, string? Version);

    internal static void MapProjectFinanceActions(this RouteGroupBuilder group)
    {
        group.MapPut("/{id:guid}/finance-override/{kind}", async (Guid id, string kind, OverrideRequest request,
            DnaKalipDbContext db, ClaimsPrincipal actor, AccessService audit, CancellationToken ct) =>
        {
            var reason = request.Reason?.Trim();
            if (kind is not ("customer" or "supplier" or "expenses") ||
                string.IsNullOrWhiteSpace(reason) || reason.Length > 500 ||
                request.AmountTry is decimal amount && (amount < 0 || amount > 9999999999999999.99m || decimal.Round(amount, 2) != amount))
                return Results.BadRequest(new { message = "Geçerli bir tutar (en fazla iki ondalık) ve gerekçe girin." });
            var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            if (request.Version != Convert.ToBase64String(project.Version))
                return Results.Conflict(new { message = "Proje değişti. Özeti yenileyip tekrar deneyin." });

            // Lock the project version before touching the override. Both saves belong to one transaction.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            project.UpdatedAt = DateTimeOffset.UtcNow;
            db.Entry(project).Property(p => p.UpdatedAt).IsModified = true;
            await db.SaveChangesAsync(ct);
            var overrides = db.Set<ProjectFinanceOverride>();
            var item = await overrides.FindAsync([id, kind], ct);
            var previousAmountTry = item?.AmountTry;
            if (request.AmountTry is decimal value)
            {
                if (item is null) { item = new ProjectFinanceOverride { ProjectId = id, Kind = kind }; overrides.Add(item); }
                item.AmountTry = value;
                item.Reason = reason;
            }
            else if (item is not null) overrides.Remove(item);
            audit.Audit(actor, "project.finance-override", id, new { kind, previousAmountTry, request.AmountTry, reason },
                workOrderNumber: project.WorkOrderNumber);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Permissions.FinanceView, Permissions.FinanceEdit);
    }
}
