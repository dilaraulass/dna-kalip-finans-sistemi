using System.Security.Claims;
using System.Text.Json.Nodes;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Services.Projects;

internal sealed record ProjectDocumentLink(Guid? Id, string? WorkOrderNumber, IResult? Error = null)
{
    internal static async Task<ProjectDocumentLink> ResolveAsync(DnaKalipDbContext db, ClaimsPrincipal user,
        Guid? requested, bool clear, Guid? existing, string? savedNumber, string? manualNumber, CancellationToken ct)
    {
        if (clear && requested.HasValue)
            return new(null, null, Results.BadRequest(new { message = "Proje seçimi ve bağlantıyı kaldırma birlikte gönderilemez." }));
        var target = clear ? null : requested ?? existing;
        if (target == existing)
            return new(target, target.HasValue ? savedNumber : manualNumber);
        if (!user.Has(Permissions.ProjectsView)) return new(null, null, Results.Forbid());
        if (target is null) return new(null, manualNumber);

        var number = await db.Projects.Where(p => p.Id == target).Select(p => p.WorkOrderNumber).SingleOrDefaultAsync(ct);
        return number is null
            ? new(null, null, Results.ValidationProblem(new Dictionary<string, string[]> { ["projectId"] = ["Geçerli bir proje seçin."] }))
            : new(target, number);
    }

    internal string? SyncContractForm(string? json)
    {
        if (!Id.HasValue || json is null) return json;
        if (JsonNode.Parse(json) is not JsonObject form) return json;
        form["workOrderNumber"] = WorkOrderNumber;
        return form.ToJsonString();
    }
}
