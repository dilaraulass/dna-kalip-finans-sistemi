using System.Security.Claims;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;

namespace DnaKalip.Api.Services.Contracts;

internal static class ContractReadScope
{
    internal static IQueryable<Contract> VisibleTo(this IQueryable<Contract> query, ClaimsPrincipal principal)
    {
        if (principal.IsInRole(AppRoles.Admin)) return query;
        var userId = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return query.Where(c => c.WorkflowStatus == "active" || c.CreatedByUserId == userId || c.AssignedToUserId == userId);
    }
}
