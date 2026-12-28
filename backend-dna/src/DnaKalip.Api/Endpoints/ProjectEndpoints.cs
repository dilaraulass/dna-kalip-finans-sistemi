using System.Globalization;
using System.Numerics;
using System.Security.Claims;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Dtos.Projects;
using DnaKalip.Api.Entities;
using DnaKalip.Api.Services.Security;
using DnaKalip.Api.Services.Projects;
using DnaKalip.Api.Services.Contracts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Endpoints;

public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/projects").RequireAuthorization(Permissions.ProjectsView).WithTags("Projects");
        group.MapProjectSuggestions();
        group.MapProjectTrackingActions();
        group.MapProjectFinanceActions();
        group.MapGet("/{id:guid}/finance-summary", ProjectFinanceSummary.ReadAsync)
            .RequireAuthorization(Permissions.FinanceView);
        group.MapGet("/{id:guid}/contracts", async (Guid id, ClaimsPrincipal principal, DnaKalipDbContext db, CancellationToken ct) =>
        {
            if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) return Results.NotFound();
            var contracts = await db.Contracts.AsNoTracking().VisibleTo(principal)
                .Where(c => c.ProjectId == id && !c.IsArchived &&
                    (c.FinanceTab == FinanceTabs.Customer || c.FinanceTab == FinanceTabs.Supplier))
                .OrderByDescending(c => c.ContractDate).ThenBy(c => c.ContractNumber)
                .Select(c => new
                {
                    c.Id, c.FinanceTab, c.ContractNumber, c.ContractDate, c.WorkflowStatus, c.ContractType, c.CompanyId,
                    CompanyName = c.Company == null ? null : c.Company.Name,
                    MoldNumbers = c.MoldCoverage.OrderBy(link => link.SupplierAssignment.Mold.Number)
                        .Select(link => link.SupplierAssignment.Mold.Number).ToList(),
                }).ToListAsync(ct);
            return Results.Ok(contracts);
        }).RequireAuthorization(Permissions.ContractsView);
        group.MapGet("/{id:guid}/contract-mold-options", async (Guid id, Guid companyId, DnaKalipDbContext db, CancellationToken ct) =>
            Results.Ok(await ContractMoldLinks.Eligible(db, id, companyId).OrderBy(s => s.Mold.Number)
                .Select(s => new { s.Id, MoldNumber = s.Mold.Number }).ToListAsync(ct)))
            .RequireAuthorization(Permissions.ContractsEdit);
        group.MapGet("/{id:guid}/supplier-contract-options", async (Guid id, Guid companyId, DnaKalipDbContext db, CancellationToken ct) =>
            Results.Ok(await ProjectInvoiceCost.SupplierContracts(db, id).Where(c => c.CompanyId == companyId)
                .OrderBy(c => c.ContractNumber).Select(c => new { c.Id, c.ContractNumber }).ToListAsync(ct)))
            .RequireAuthorization(Permissions.ExpensesEdit);
        group.MapGet("", async (int? page, string? search, bool? includeFinance, ClaimsPrincipal actor, DnaKalipDbContext db, CancellationToken ct) =>
        {
            if (includeFinance == true && !actor.Has(Permissions.FinanceView)) return Results.Forbid();
            const int pageSize = 25;
            var pageIndex = page ?? 0;
            var term = Clean(search);
            if (pageIndex < 0 || pageIndex > int.MaxValue / pageSize || term?.Length > 100)
                return Results.BadRequest(new { message = "Sayfa veya arama değeri geçersiz." });
            var projects = db.Projects.AsNoTracking();
            if (term is not null)
                projects = projects.Where(p => p.WorkOrderNumber.Contains(term) ||
                    (p.ProjectCode != null && p.ProjectCode.Contains(term)) ||
                    (p.RfqNumber != null && p.RfqNumber.Contains(term)) ||
                    db.Companies.Any(c => c.Id == p.CustomerId && c.Name.Contains(term)));

            var totalCount = await projects.CountAsync(ct);
            var items = await projects.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id)
                .Skip(pageIndex * pageSize).Take(pageSize)
                .Select(p => new
                {
                    p.Id, p.WorkOrderNumber, p.ProjectCode, p.RfqNumber, p.PlannedEndDate, p.CompletedOn,
                    p.PlannedStartDate, p.PlannedFirstSampleDate, p.ActualStartDate, p.ActualFirstSampleDate, p.ActualEndDate, p.Version,
                    CustomerName = db.Companies.Where(c => c.Id == p.CustomerId).Select(c => c.Name).First(),
                    ProjectTypeName = db.ProjectTypes.Where(t => t.Id == p.ProjectTypeId).Select(t => t.Name).First(),
                }).ToListAsync(ct);
            if (includeFinance != true) return Results.Ok(new { items, totalCount, pageSize });
            var summaries = await ProjectFinanceSummary.ReadManyAsync(items.Select(p => p.Id).ToArray(), db, ct);
            return Results.Ok(new { items, totalCount, pageSize, finance = summaries.ToDictionary(pair => pair.Key, pair => new
            {
                customer = pair.Value.CustomerContracts.Total, supplier = pair.Value.SupplierContracts.Total,
                expenses = pair.Value.ExpenseInvoices.Total, profit = pair.Value.ProjectedProfit,
                hasManual = new[] { pair.Value.CustomerContracts, pair.Value.SupplierContracts, pair.Value.ExpenseInvoices }
                    .Any(g => g.OverrideReason is not null),
            }) });
        });
        group.MapGet("/{id:guid}", async (Guid id, DnaKalipDbContext db, CancellationToken ct) =>
        {
            var project = await db.Projects.AsNoTracking().WithMolds().Include(p => p.References)
                .AsSplitQuery().SingleOrDefaultAsync(p => p.Id == id, ct);
            return project is null ? Results.NotFound() : Results.Ok(ToResponse(project));
        });
        group.MapGet("/work-order-suggestion", async (DnaKalipDbContext db, CancellationToken ct) =>
            Results.Ok(new { workOrderNumber = await SuggestAsync(db, ct) }))
            .RequireAuthorization(Permissions.ProjectsEdit);
        group.MapGet("/types", async (DnaKalipDbContext db, CancellationToken ct) => Results.Ok(
            await db.ProjectTypes.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct)));
        group.MapGet("/operation-types", async (DnaKalipDbContext db, CancellationToken ct) => Results.Ok(
            await db.OperationTypes.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct)));

        group.MapPost("", async (SaveProjectRequest request, DnaKalipDbContext db, ClaimsPrincipal actor,
            AccessService access, CancellationToken ct) =>
        {
            var errors = await ValidateAsync(request, false, db, ct);
            var references = ProjectReferences.Parse(request.References, errors);
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var number = Clean(request.WorkOrderNumber);
            var project = new Project();
            if (number is null)
            {
                number = await SuggestAsync(db, ct);
                if (number is null) return NumberUnavailable();
            }
            Apply(project, request, number);
            ProjectMolds.Apply(project, request.Molds, db);
            ProjectReferences.Apply(project, references, db);
            db.Projects.Add(project);
            access.Audit(actor, "project.create", project.Id, new { moldCount = project.Molds.Count, project.CompletedOn }, workOrderNumber: number);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (IsDuplicate(ex)) { return await NumberConflictAsync(db, ct); }
            catch (DbUpdateException ex) when (IsDuplicateReference(ex)) { return ReferenceConflict(); }
            return Results.Created($"/api/projects/{project.Id}", ToResponse(project));
        }).RequireAuthorization(Permissions.ProjectsEdit);

        group.MapPut("/{id:guid}", async (Guid id, SaveProjectRequest request, DnaKalipDbContext db,
            ClaimsPrincipal actor, AccessService access, CancellationToken ct) =>
        {
            var project = await db.Projects.WithMolds().Include(p => p.References).AsSplitQuery().SingleOrDefaultAsync(p => p.Id == id, ct);
            if (project is null) return Results.NotFound();
            var errors = await ValidateAsync(request, true, db, ct);
            var references = ProjectReferences.Parse(request.References, errors);
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            if (!Convert.FromBase64String(request.Version!).AsSpan().SequenceEqual(project.Version))
                return Results.Conflict(new { code = "project_version_conflict", message = "Proje başka bir kullanıcı tarafından değiştirildi. Yenileyip tekrar deneyin." });

            var number = Clean(request.WorkOrderNumber)!;
            var previousWorkOrderNumber = project.WorkOrderNumber;
            var previousCompletedOn = project.CompletedOn;
            Apply(project, request, number);
            ProjectMolds.Apply(project, request.Molds, db);
            ProjectReferences.Apply(project, references, db);
            // Force a version check even when the submitted business fields have not changed.
            db.Entry(project).Property(p => p.UpdatedAt).IsModified = true;
            access.Audit(actor, "project.update", project.Id,
                new { previousWorkOrderNumber, moldCount = project.Molds.Count, previousCompletedOn, project.CompletedOn },
                workOrderNumber: number);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new { code = "project_version_conflict", message = "Proje başka bir kullanıcı tarafından değiştirildi. Yenileyip tekrar deneyin." });
            }
            catch (DbUpdateException ex) when (IsDuplicate(ex)) { return await NumberConflictAsync(db, ct); }
            catch (DbUpdateException ex) when (IsDuplicateReference(ex)) { return ReferenceConflict(); }
            catch (DbUpdateException ex) when (ContractMoldLinks.IsAssignmentConflict(ex))
            {
                return Results.Conflict(new { message = "Bir sözleşmeye bağlı kalıp veya tedarikçi kaldırıldı. Önce sözleşmedeki kalıp bağlantısını kaldırın." });
            }
            return Results.Ok(ToResponse(project));
        }).RequireAuthorization(Permissions.ProjectsEdit);
        return app;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsDuplicateReference(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql &&
        sql.Message.Contains("IX_ProjectReferences_ProjectId_ReferenceNumber", StringComparison.Ordinal);
    private static IResult ReferenceConflict() => Results.ValidationProblem(new Dictionary<string, string[]>
        { ["references"] = ["Aynı projede tekrarlanan referans numarası kullanılamaz."] });
    private static bool IsDuplicate(DbUpdateException ex) => ex.InnerException is SqlException { Number: 2601 or 2627 } sql &&
        sql.Message.Contains("IX_Projects_WorkOrderNumber", StringComparison.Ordinal);
    private static IResult NumberUnavailable() => Results.Conflict(new
    {
        code = "work_order_sequence_exhausted", message = "Otomatik iş emri numarası üretilemedi. Bir numara girin.",
    });

    private static async Task<IResult> NumberConflictAsync(DnaKalipDbContext db, CancellationToken ct) =>
        Results.Conflict(new
        {
            code = "work_order_conflict",
            message = "Bu iş emri numarası kullanılıyor. Farklı bir numara seçin.",
            suggestedWorkOrderNumber = await SuggestAsync(db, ct),
        });

    private static async Task<string?> SuggestAsync(DnaKalipDbContext db, CancellationToken ct)
    {
        var numbers = db.Projects.Select(p => (string?)p.WorkOrderNumber)
            .Union(db.Contracts.Select(c => c.WorkOrderNumber))
            .Union(db.ExpenseInvoices.Select(i => i.WorkOrderNumber));
        var max = BigInteger.Zero;
        await foreach (var value in numbers.AsAsyncEnumerable().WithCancellation(ct))
        {
            var number = Clean(value);
            if (number is not null && BigInteger.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                max = BigInteger.Max(max, parsed);
        }
        var next = (max + 1).ToString(CultureInfo.InvariantCulture);
        return next.Length <= 50 ? next : null;
    }

    private static async Task<Dictionary<string, string[]>> ValidateAsync(
        SaveProjectRequest request, bool updating, DnaKalipDbContext db, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var number = Clean(request.WorkOrderNumber);
        if (number?.Length > 50 || number?.Any(char.IsControl) == true || (updating && number is null))
            errors["workOrderNumber"] = ["İş emri numarası geçerli olmalı ve 50 karakteri aşmamalı."];
        if (Clean(request.ProjectCode)?.Length > 50) errors["projectCode"] = ["Proje kodu en fazla 50 karakter olabilir."];
        if (Clean(request.RfqNumber)?.Length > 100) errors["rfqNumber"] = ["RFQ numarası en fazla 100 karakter olabilir."];
        if (updating && (request.Version is not { Length: 12 } version ||
            !Convert.TryFromBase64String(version, new byte[8], out var length) || length != 8))
            errors["version"] = ["Projeyi düzenlemek için geçerli kayıt sürümü gerekli."];
        if (!DatesInOrder(request.PlannedStartDate, request.PlannedFirstSampleDate, request.PlannedEndDate))
            errors["plannedDates"] = ["Planlanan tarihler başlangıç, ilk numune ve bitiş sırasına uymalı."];
        if (!DatesInOrder(request.ActualStartDate, request.ActualFirstSampleDate, request.ActualEndDate))
            errors["actualDates"] = ["Gerçekleşen tarihler başlangıç, ilk numune ve bitiş sırasına uymalı."];
        if (request.IsCompleted == true && request.CompletedOn is null)
            errors["completedOn"] = ["Projeyi tamamlamak için tamamlanma tarihi girin."];
        if (request.IsCompleted != true && request.CompletedOn is not null)
            errors["completedOn"] = ["Tamamlanma tarihi için projeyi tamamlandı olarak işaretleyin."];
        if (errors.Count > 0) return errors;

        if (!await db.Companies.AnyAsync(c => c.Id == request.CustomerId, ct))
            errors["customerId"] = ["Geçerli bir müşteri seçin."];
        if (request.EndCustomerId is Guid endCustomerId && !await db.Companies.AnyAsync(c => c.Id == endCustomerId, ct))
            errors["endCustomerId"] = ["Geçerli bir ana müşteri seçin."];
        if (!await db.ProjectTypes.AnyAsync(t => t.Id == request.ProjectTypeId, ct))
            errors["projectTypeId"] = ["Geçerli bir proje türü seçin."];
        await ProjectMolds.ValidateAsync(request.Molds, db, errors, ct);
        return errors;
    }

    private static bool DatesInOrder(DateOnly? start, DateOnly? sample, DateOnly? end) =>
        !(start > sample || sample > end || start > end);

    private static void Apply(Project project, SaveProjectRequest request, string number)
    {
        project.WorkOrderNumber = number;
        project.ProjectCode = Clean(request.ProjectCode);
        project.RfqNumber = Clean(request.RfqNumber);
        project.CustomerId = request.CustomerId;
        project.EndCustomerId = request.EndCustomerId;
        project.ProjectTypeId = request.ProjectTypeId;
        project.PlannedStartDate = request.PlannedStartDate;
        project.PlannedFirstSampleDate = request.PlannedFirstSampleDate;
        project.PlannedEndDate = request.PlannedEndDate;
        project.ActualStartDate = request.ActualStartDate;
        project.ActualFirstSampleDate = request.ActualFirstSampleDate;
        project.ActualEndDate = request.ActualEndDate;
        // Older clients that omit the completion fields must not reopen the project.
        if (request.IsCompleted.HasValue)
            project.CompletedOn = request.IsCompleted.Value ? request.CompletedOn : null;
        project.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static object ToResponse(Project p) => new
    {
        p.Id, p.WorkOrderNumber, p.ProjectCode, p.RfqNumber, p.CustomerId, p.EndCustomerId, p.ProjectTypeId,
        p.PlannedStartDate, p.PlannedFirstSampleDate, p.PlannedEndDate, p.ActualStartDate, p.ActualFirstSampleDate,
        p.ActualEndDate, p.CompletedOn, p.Version, p.CreatedAt, p.UpdatedAt,
        References = p.References.OrderBy(r => r.ReferenceNumber).Select(r =>
            new { r.ReferenceNumber, Image = ProjectReferences.ToDataUrl(r.ImageData) }),
        Molds = p.Molds.OrderBy(m => m.Number).Select(m => new
        {
            m.Number, m.PlannedStartDate, m.PlannedEndDate, m.ActualStartDate,
            Operations = m.Operations.OrderBy(o => o.Number).Select(o => new { o.Number, o.OperationTypeId }),
            Suppliers = m.Suppliers.OrderByDescending(s => s.IsInHouse).ThenBy(s => s.CompanyId)
                .Select(s => new { s.CompanyId, s.IsInHouse, s.ContractTypeId }),
        }),
    };
}
