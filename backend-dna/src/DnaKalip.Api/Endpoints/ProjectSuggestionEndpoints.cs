using System.Security.Claims;
using System.Text.Json;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Services.Contracts;
using DnaKalip.Api.Services.Projects;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Endpoints;

internal static class ProjectSuggestionEndpoints
{
    internal static void MapProjectSuggestions(this RouteGroupBuilder group)
    {
        var suggestions = group.MapGroup("/suggestions").RequireAuthorization(Permissions.ProjectsEdit);
        suggestions.MapGet("/rfq", async (string? search, Guid? customerId, Guid? excludeId, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var term = search?.Trim();
            if (term is null || term.Length is < 1 or > 100)
                return Results.BadRequest(new { message = "Aramak için geçerli bir RFQ numarası girin." });
            var rows = await db.Projects.AsNoTracking()
                .Where(p => p.Id != excludeId && p.RfqNumber != null && p.RfqNumber.Contains(term) &&
                    (!customerId.HasValue || p.CustomerId == customerId))
                .OrderByDescending(p => p.RfqNumber == term).ThenByDescending(p => p.UpdatedAt).ThenBy(p => p.Id)
                .Take(20)
                .Select(p => new
                {
                    p.Id, Label = p.RfqNumber, p.WorkOrderNumber,
                    CompanyName = db.Companies.Where(c => c.Id == p.CustomerId).Select(c => c.Name).First(),
                    p.RfqNumber, p.ProjectCode, p.CustomerId, p.EndCustomerId, p.ProjectTypeId,
                    p.PlannedStartDate, p.PlannedFirstSampleDate, p.PlannedEndDate,
                }).ToListAsync(ct);
            return Results.Ok(rows);
        });

        var contracts = suggestions.MapGroup("/customer-contracts").RequireAuthorization(Permissions.ContractsView);
        contracts.MapGet("", async (string? search, Guid? customerId, ClaimsPrincipal user, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var term = search?.Trim();
            if (term is null || term.Length is < 1 or > 100)
                return Results.BadRequest(new { message = "Sözleşme numarası, proje kodu veya müşteri adı girin." });
            var rows = await CustomerContracts(db, user)
                .Where(c => (!customerId.HasValue || c.CompanyId == customerId) &&
                    (c.ContractNumber.Contains(term) || (c.ProjectNumber != null && c.ProjectNumber.Contains(term)) ||
                        (c.WorkOrderNumber != null && c.WorkOrderNumber.Contains(term)) ||
                        (c.Company != null && c.Company.Name.Contains(term))))
                .OrderByDescending(c => c.ContractDate).ThenBy(c => c.ContractNumber).Take(20)
                .Select(c => new { c.Id, Label = c.ContractNumber, c.WorkOrderNumber, CompanyName = c.Company == null ? null : c.Company.Name })
                .ToListAsync(ct);
            return Results.Ok(rows);
        });

        contracts.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var source = await CustomerContracts(db, user).Where(c => c.Id == id)
                .Select(c => new { c.CompanyId, c.ProjectNumber, c.ReferenceNumber, c.FormDataJson, c.MoldCount, c.ContractType })
                .SingleOrDefaultAsync(ct);
            if (source is null) return Results.NotFound();
            var projectTypeName = source.ContractType?.Trim().ToUpperInvariant() switch
            {
                "OFT" => "OFF-TOOL", "OFT-REV" or "REV" => "REVİZYON", "MP0" => "MAP0", "FSN" => "FASON", _ => null,
            };
            var projectTypeId = projectTypeName is null ? null : await db.ProjectTypes.Where(t => t.Name == projectTypeName)
                .Select(t => (int?)t.Id).FirstOrDefaultAsync(ct);
            var reference = source.ReferenceNumber?.Trim();
            if (reference is { Length: > 150 } || reference?.Any(char.IsControl) == true) reference = null;
            var code = source.ProjectNumber?.Trim();
            return Results.Ok(new
            {
                CustomerId = source.CompanyId, ProjectCode = code?.Length <= 50 ? code : null, ProjectTypeId = projectTypeId,
                MoldCount = source.MoldCount is > 0 and <= 50 ? (int?)source.MoldCount : null,
                ReferenceNumber = reference,
                ReferenceImage = string.IsNullOrEmpty(reference) ? null : ReadReferenceImage(source.FormDataJson),
            });
        });
    }

    private static IQueryable<Entities.Contract> CustomerContracts(DnaKalipDbContext db, ClaimsPrincipal user) =>
        db.Contracts.AsNoTracking().VisibleTo(user).Where(c => c.FinanceTab == FinanceTabs.Customer && !c.IsArchived);

    private static string? ReadReferenceImage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("partImage", out var image) && image.ValueKind == JsonValueKind.String
                ? ProjectReferences.SanitizeImage(image.GetString()) : null;
        }
        catch (JsonException) { return null; }
    }
}
