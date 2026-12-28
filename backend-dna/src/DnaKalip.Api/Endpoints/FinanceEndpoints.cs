using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Dtos.Finance;
using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Xml.Linq;
using System.Security.Claims;
using DnaKalip.Api.Services.Security;
using DnaKalip.Api.Services.Projects;

namespace DnaKalip.Api.Endpoints;

public static class FinanceEndpoints
{
    private const int ApproachingDueDays = 14;
    private const string TcmbTodayRatesUrl = "https://www.tcmb.gov.tr/kurlar/today.xml";

    public static IEndpointRouteBuilder MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/finance")
            .RequireAuthorization(AuthPolicies.AuthenticatedUser)
            .AddEndpointFilter<FinancialVisibilityFilter>()
            .WithTags("Finance");

        group.MapGet("/expense-types", async (DnaKalipDbContext db, CancellationToken cancellationToken) =>
            Results.Ok(await db.ExpenseTypes.AsNoTracking().OrderBy(type => type.Name)
                .Select(type => new { type.Id, type.Name }).ToListAsync(cancellationToken)));

        group.MapGet("/companies/{companyId:guid}/expense-defaults", async (
            Guid companyId, DnaKalipDbContext db, CancellationToken cancellationToken) =>
        {
            var defaults = await db.ExpenseInvoices.AsNoTracking()
                .Where(invoice => invoice.CompanyId == companyId && !invoice.IsArchived)
                .OrderByDescending(invoice => invoice.CreatedAt)
                .ThenByDescending(invoice => invoice.Id)
                .Select(invoice => new { invoice.DueDays, invoice.ExpenseTypeId })
                .FirstOrDefaultAsync(cancellationToken);
            return defaults is null ? Results.NoContent() : Results.Ok(defaults);
        });

        group.MapGet("/dashboard", async (
            DnaKalipDbContext db,
            CancellationToken cancellationToken) =>
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var paymentMilestones = await db.ContractMilestones
                .AsNoTracking()
                .Where(milestone => !milestone.Contract.IsArchived && milestone.Contract.WorkflowStatus == "active")
                .OrderBy(milestone => milestone.Contract.ContractDate)
                .ThenBy(milestone => milestone.Contract.ContractNumber)
                .ThenBy(milestone => milestone.SortOrder)
                .Select(milestone => new
                {
                    milestone.Id,
                    milestone.ContractId,
                    milestone.TrackingKey,
                    milestone.MilestoneIndex,
                    milestone.Condition,
                    milestone.SubMilestoneName,
                    milestone.Rate,
                    milestone.Amount,
                    milestone.DueDays,
                    ContractNumber = milestone.Contract.ContractNumber,
                    FinanceTab = milestone.Contract.FinanceTab,
                    Company = milestone.Contract.Company == null
                        ? "-"
                        : milestone.Contract.Company.Name,
                    WorkOrder = milestone.Contract.WorkOrderNumber,
                    ReferenceNumber = milestone.Contract.ReferenceNumber,
                    ContractDate = milestone.Contract.ContractDate,
                    ContractAmount = milestone.Contract.TotalAmount,
                    ContractCurrency = milestone.Contract.Currency,
                    ExchangeRateType = milestone.Contract.ExchangeRateType,
                    FixedExchangeRate = milestone.Contract.FixedExchangeRate,
                    InvoiceIssued = milestone.Contract.InvoiceIssued,
                    InvoiceNumber = milestone.Contract.InvoiceNumber,
                    InvoiceDataConflict = milestone.Contract.InvoiceDataConflict,
                    PaymentTracking = milestone.PaymentTracking == null
                        ? null
                        : new
                        {
                            milestone.PaymentTracking.ApprovalDate,
                            milestone.PaymentTracking.PaymentDate,
                            milestone.PaymentTracking.Status,
                            milestone.PaymentTracking.DueDaysOverride,
                        },
                })
                .ToListAsync(cancellationToken);

            var paymentResponses = paymentMilestones
                .Select(milestone =>
                {
                    var paymentStatus = milestone.PaymentTracking?.Status == PaymentStatuses.Paid
                        ? PaymentStatuses.Paid
                        : PaymentStatuses.Pending;
                    var activeDueDays = milestone.PaymentTracking?.DueDaysOverride
                        ?? milestone.DueDays;
                    var status = GetStatus(
                        paymentStatus,
                        milestone.PaymentTracking?.PaymentDate ??
                            milestone.PaymentTracking?.ApprovalDate,
                        today);

                    return new FinancePaymentMilestoneResponse(
                        milestone.Id,
                        milestone.ContractId,
                        milestone.TrackingKey,
                        milestone.ContractNumber,
                        milestone.FinanceTab,
                        milestone.Company,
                        NormalizeDisplayValue(milestone.WorkOrder),
                        NormalizeDisplayValue(milestone.ReferenceNumber),
                        milestone.ContractDate,
                        milestone.ContractAmount,
                        NormalizeCurrency(milestone.ContractCurrency),
                        NormalizeCurrency(milestone.ContractCurrency),
                        NormalizeExchangeRateType(milestone.ExchangeRateType),
                        milestone.FixedExchangeRate,
                        milestone.Rate,
                        NormalizeDisplayValue(milestone.Condition),
                        milestone.SubMilestoneName ?? string.Empty,
                        milestone.Amount,
                        milestone.DueDays,
                        activeDueDays,
                        milestone.PaymentTracking?.ApprovalDate,
                        milestone.PaymentTracking?.PaymentDate,
                        paymentStatus,
                        milestone.InvoiceIssued,
                        milestone.InvoiceNumber ?? string.Empty,
                        milestone.InvoiceDataConflict,
                        status.StatusKey,
                        status.Status,
                        status.DaysUntilDue,
                        milestone.MilestoneIndex);
                })
                .ToList();

            var expenseInvoices = await db.ExpenseInvoices
                .AsNoTracking()
                .Where(invoice => !invoice.IsArchived)
                .OrderBy(invoice => invoice.InvoiceDate)
                .ThenBy(invoice => invoice.WorkOrderNumber)
                .Select(invoice => new
                {
                    invoice.Id,
                    invoice.CompanyId,
                    CompanyName = invoice.Company == null
                        ? null
                        : invoice.Company.Name,
                    invoice.WorkOrderNumber,
                    invoice.ProjectId,
                    invoice.ProjectCostKind,
                    invoice.SupplierContractId,
                    invoice.ExpenseTypeId,
                    InvoiceType = invoice.ExpenseType == null ? invoice.InvoiceType : invoice.ExpenseType.Name,
                    invoice.Description,
                    invoice.Amount,
                    invoice.Currency,
                    invoice.InvoiceDate,
                    invoice.DueDays,
                    invoice.PaymentDate,
                    invoice.Status,
                    invoice.InvoiceIssued,
                    invoice.InvoiceNumber,
                })
                .ToListAsync(cancellationToken);

            var expenseResponses = expenseInvoices
                .Select(invoice =>
                {
                    var paymentStatus = invoice.Status == PaymentStatuses.Paid
                        ? PaymentStatuses.Paid
                        : PaymentStatuses.Pending;
                    var expectedPaymentDate = invoice.InvoiceDate.AddDays(invoice.DueDays);
                    var paymentDateDifference = invoice.PaymentDate.HasValue
                        ? invoice.PaymentDate.Value.DayNumber - expectedPaymentDate.DayNumber
                        : (int?)null;
                    var status = GetStatus(
                        paymentStatus,
                        invoice.PaymentDate ?? expectedPaymentDate,
                        today);

                    return new FinanceExpenseInvoiceResponse(
                        invoice.Id,
                        invoice.CompanyId,
                        NormalizeDisplayValue(invoice.WorkOrderNumber, "GENEL"),
                        NormalizeDisplayValue(invoice.InvoiceType),
                        NormalizeDisplayValue(invoice.CompanyName ?? invoice.Description),
                        invoice.Amount,
                        NormalizeCurrency(invoice.Currency),
                        invoice.InvoiceDate,
                        invoice.DueDays,
                        invoice.PaymentDate,
                        expectedPaymentDate,
                        paymentDateDifference,
                        paymentStatus,
                        invoice.InvoiceIssued,
                        invoice.InvoiceNumber ?? string.Empty,
                        status.StatusKey,
                        status.Status,
                        status.DaysUntilDue,
                        invoice.ExpenseTypeId,
                        invoice.ProjectId, invoice.ProjectCostKind, invoice.SupplierContractId);
                })
                .ToList();

            var exchangeRateRows = await db.ExchangeRates
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var exchangeRates = exchangeRateRows
                .GroupBy(rate => NormalizeCurrency(rate.Currency))
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderByDescending(rate => rate.CreatedAt)
                        .ThenByDescending(rate => rate.EffectiveDate)
                        .First()
                        .RateToTry);

            exchangeRates[Currencies.Try] = 1;

            return Results.Ok(new FinanceDashboardResponse(
                paymentResponses,
                expenseResponses,
                exchangeRates));
        })
        .WithName("GetFinanceDashboard");

        group.MapGet("/exchange-rates", async (
            DnaKalipDbContext db,
            CancellationToken cancellationToken) =>
        {
            var exchangeRateRows = await db.ExchangeRates
                .AsNoTracking()
                .ToListAsync(cancellationToken);

            var latestRates = exchangeRateRows
                .GroupBy(rate => NormalizeCurrency(rate.Currency))
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .OrderByDescending(rate => rate.CreatedAt)
                        .ThenByDescending(rate => rate.EffectiveDate)
                        .First());

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var rates = new List<ExchangeRateResponse>
            {
                new(
                    Currencies.Try,
                    1,
                    today,
                    DateTimeOffset.UtcNow),
            };

            foreach (var currency in new[] { Currencies.Eur, Currencies.Usd })
            {
                if (latestRates.TryGetValue(currency, out var rate))
                {
                    rates.Add(new ExchangeRateResponse(
                        NormalizeCurrency(rate.Currency),
                        rate.RateToTry,
                        rate.EffectiveDate,
                        rate.CreatedAt));
                }
            }

            return Results.Ok(rates);
        })
        .WithName("GetExchangeRates").RequireAuthorization(Permissions.FinanceView);

        group.MapGet("/exchange-rates/live", async (
            HttpClient httpClient,
            CancellationToken cancellationToken) =>
        {
            try
            {
                using var response = await httpClient.GetAsync(
                    TcmbTodayRatesUrl,
                    cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    return Results.Problem(
                        "TCMB kur servisine ulaşılamadı.",
                        statusCode: StatusCodes.Status502BadGateway);
                }

                var xmlContent = await response.Content.ReadAsStringAsync(cancellationToken);
                var document = XDocument.Parse(xmlContent);
                var effectiveDate = GetTcmbEffectiveDate(document);
                var exchangeRates = new Dictionary<string, decimal>
                {
                    [Currencies.Try] = 1,
                    [Currencies.Eur] = GetTcmbSellingRate(document, Currencies.Eur),
                    [Currencies.Usd] = GetTcmbSellingRate(document, Currencies.Usd),
                };

                return Results.Ok(new LiveExchangeRatesResponse(
                    exchangeRates,
                    effectiveDate,
                    "TCMB Gösterge Niteliğindeki Döviz Satış Kurları"));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return Results.Problem(
                    "Güncel kur bilgileri okunamadı.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
        })
        .WithName("GetLiveExchangeRates").RequireAuthorization(Permissions.ExpensesEdit);

        group.MapPut("/exchange-rates/{currency}", async (
            string currency,
            UpsertExchangeRateRequest request,
            DnaKalipDbContext db,
            CancellationToken cancellationToken) =>
        {
            var normalizedCurrency = NormalizeCurrency(currency);
            var validationErrors = ValidateExchangeRateRequest(
                normalizedCurrency,
                request);

            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var effectiveDate = request.EffectiveDate ??
                DateOnly.FromDateTime(DateTime.UtcNow);

            var exchangeRate = await db.ExchangeRates
                .FirstOrDefaultAsync(
                    item =>
                        item.Currency == normalizedCurrency &&
                        item.EffectiveDate == effectiveDate,
                    cancellationToken);

            if (exchangeRate is null)
            {
                exchangeRate = new ExchangeRate
                {
                    Currency = normalizedCurrency,
                    EffectiveDate = effectiveDate,
                };

                db.ExchangeRates.Add(exchangeRate);
            }

            exchangeRate.RateToTry = request.RateToTry;
            exchangeRate.CreatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new ExchangeRateResponse(
                exchangeRate.Currency,
                exchangeRate.RateToTry,
                exchangeRate.EffectiveDate,
                exchangeRate.CreatedAt));
        })
        .WithName("UpsertExchangeRate").RequireAuthorization(Permissions.ExpensesEdit);

        app.MapPut("/api/contract-milestones/{milestoneId:guid}/payment-tracking", async (
            Guid milestoneId,
            UpdatePaymentTrackingRequest request,
            ClaimsPrincipal principal,
            AccessService access,
            DnaKalipDbContext db,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = ValidatePaymentTrackingRequest(request);

            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var milestone = await db.ContractMilestones
                .Include(item => item.Contract)
                .FirstOrDefaultAsync(
                    item => item.Id == milestoneId,
                    cancellationToken);

            if (milestone is null)
            {
                return Results.NotFound();
            }

            var paymentTracking = await db.PaymentTrackings
                .FirstOrDefaultAsync(
                    item => item.ContractMilestoneId == milestoneId,
                    cancellationToken);

            if (milestone.Contract.IsArchived || milestone.Contract.WorkflowStatus != "active") return Results.Forbid();
            if (!principal.Has(Permissions.MilestonesApprove) &&
                (request.ApprovalDate != paymentTracking?.ApprovalDate || request.DueDaysOverride != paymentTracking?.DueDaysOverride)) return Results.Forbid();
            if (!principal.Has(Permissions.PaymentsEdit) &&
                (request.PaymentDate != paymentTracking?.PaymentDate || request.Status != (paymentTracking?.Status ?? PaymentStatuses.Pending) || request.InvoiceIssued.HasValue)) return Results.Forbid();
            if (!principal.Has(Permissions.MilestonesApprove) && !principal.Has(Permissions.PaymentsEdit)) return Results.Forbid();

            if (request.ApprovalDate != paymentTracking?.ApprovalDate)
                access.Audit(principal, "milestone.update", milestoneId, new { milestone.TrackingKey }, milestone.Contract);
            if ((request.DueDaysOverride ?? milestone.DueDays) != (paymentTracking?.DueDaysOverride ?? milestone.DueDays))
                access.Audit(principal, "milestone.due-days", milestoneId, new { milestone.TrackingKey }, milestone.Contract);
            if (request.PaymentDate != paymentTracking?.PaymentDate || request.Status != (paymentTracking?.Status ?? PaymentStatuses.Pending))
                access.Audit(principal, "payment.update", milestoneId, new { milestone.TrackingKey }, milestone.Contract);
            if (request.InvoiceIssued.HasValue &&
                (request.InvoiceIssued.Value != milestone.Contract.InvoiceIssued ||
                 (request.InvoiceIssued.Value ? NormalizeOptional(request.InvoiceNumber) : null) != milestone.Contract.InvoiceNumber))
                access.Audit(principal, "invoice.update", milestoneId, new { milestone.TrackingKey }, milestone.Contract);

            if (paymentTracking is null)
            {
                paymentTracking = new PaymentTracking
                {
                    ContractMilestoneId = milestoneId,
                };

                db.PaymentTrackings.Add(paymentTracking);
            }

            paymentTracking.ApprovalDate = request.ApprovalDate;
            paymentTracking.PaymentDate = request.PaymentDate;
            paymentTracking.Status = request.Status.Trim().ToLowerInvariant();
            paymentTracking.DueDaysOverride = request.DueDaysOverride;
            if (request.InvoiceIssued.HasValue)
            {
                milestone.Contract.InvoiceIssued = request.InvoiceIssued.Value;
                milestone.Contract.InvoiceNumber = request.InvoiceIssued.Value
                    ? NormalizeOptional(request.InvoiceNumber)
                    : null;
                milestone.Contract.InvoiceDataConflict = false;
            }

            await db.SaveChangesAsync(cancellationToken);

            return Results.NoContent();
        })
        .RequireAuthorization(AuthPolicies.AuthenticatedUser)
        .WithTags("Finance")
        .WithName("UpdatePaymentTracking");

        app.MapPost("/api/expense-invoices", async (
            CreateExpenseInvoiceRequest request,
            DnaKalipDbContext db,
            ClaimsPrincipal principal,
            AccessService access,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = ValidateExpenseInvoiceRequest(
                request.CompanyId,
                request.Description,
                request.Amount,
                request.Currency,
                request.DueDays,
                request.Status,
                request.InvoiceIssued,
                request.InvoiceNumber);

            await AddCompanyValidationErrorsAsync(
                db,
                validationErrors,
                request.CompanyId,
                cancellationToken);

            var expenseType = await ValidateExpenseTypeAsync(db, request.ExpenseTypeId, validationErrors, cancellationToken);

            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var companyName = await GetCompanyNameAsync(
                db,
                request.CompanyId!.Value,
                cancellationToken);

            var projectLink = await ProjectDocumentLink.ResolveAsync(db, principal, request.ProjectId, false,
                null, null, NormalizeOptional(request.WorkOrderNumber), cancellationToken);
            if (projectLink.Error is not null) return projectLink.Error;
            var invoice = new ExpenseInvoice
            {
                CompanyId = request.CompanyId,
                WorkOrderNumber = projectLink.WorkOrderNumber,
                ProjectId = projectLink.Id,
                ExpenseTypeId = expenseType!.Id,
                InvoiceType = expenseType.Name,
                Description = NormalizeOptional(request.Description) ?? companyName ?? string.Empty,
                Amount = request.Amount,
                Currency = NormalizeCurrency(request.Currency),
                InvoiceDate = request.InvoiceDate,
                DueDays = request.DueDays,
                PaymentDate = request.PaymentDate,
                Status = request.Status.Trim().ToLowerInvariant(),
                InvoiceIssued = request.InvoiceIssued,
                InvoiceNumber = request.InvoiceIssued
                    ? NormalizeOptional(request.InvoiceNumber)
                    : null,
            };

            var costError = await ProjectInvoiceCost.ApplyAsync(db, invoice, projectLink.Id, request.CompanyId,
                request.ProjectCostKind, request.SupplierContractId, principal.Has(Permissions.ProjectsView), cancellationToken);
            if (costError is not null) return costError;
            db.ExpenseInvoices.Add(invoice);
            access.Audit(principal, "expense.create", invoice.Id,
                new { invoice.CompanyId, invoice.InvoiceNumber }, workOrderNumber: invoice.WorkOrderNumber);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/expense-invoices/{invoice.Id}", new
            {
                invoice.Id,
            });
        })
        .RequireAuthorization(AuthPolicies.AuthenticatedUser)
        .WithTags("Finance")
        .WithName("CreateExpenseInvoice").RequireAuthorization(Permissions.ExpensesEdit);

        app.MapPut("/api/expense-invoices/{id:guid}", async (
            Guid id,
            UpdateExpenseInvoiceRequest request,
            DnaKalipDbContext db,
            ClaimsPrincipal principal,
            AccessService access,
            CancellationToken cancellationToken) =>
        {
            var validationErrors = ValidateExpenseInvoiceRequest(
                request.CompanyId,
                request.Description,
                request.Amount,
                request.Currency,
                request.DueDays,
                request.Status,
                request.InvoiceIssued,
                request.InvoiceNumber);

            await AddCompanyValidationErrorsAsync(
                db,
                validationErrors,
                request.CompanyId,
                cancellationToken);

            var expenseType = await ValidateExpenseTypeAsync(db, request.ExpenseTypeId, validationErrors, cancellationToken);

            if (validationErrors.Count > 0)
            {
                return Results.ValidationProblem(validationErrors);
            }

            var invoice = await db.ExpenseInvoices
                .FirstOrDefaultAsync(
                    item => item.Id == id,
                    cancellationToken);

            if (invoice is null)
            {
                return Results.NotFound();
            }

            var companyName = await GetCompanyNameAsync(
                db,
                request.CompanyId!.Value,
                cancellationToken);

            var projectLink = await ProjectDocumentLink.ResolveAsync(db, principal, request.ProjectId, request.ClearProject,
                invoice.ProjectId, invoice.WorkOrderNumber, NormalizeOptional(request.WorkOrderNumber), cancellationToken);
            if (projectLink.Error is not null) return projectLink.Error;
            var costError = await ProjectInvoiceCost.ApplyAsync(db, invoice, projectLink.Id, request.CompanyId,
                request.ProjectCostKind, request.SupplierContractId, principal.Has(Permissions.ProjectsView), cancellationToken);
            if (costError is not null) return costError;
            invoice.CompanyId = request.CompanyId;
            invoice.WorkOrderNumber = projectLink.WorkOrderNumber;
            invoice.ProjectId = projectLink.Id;
            invoice.ExpenseTypeId = expenseType!.Id;
            invoice.InvoiceType = expenseType.Name;
            invoice.Description = NormalizeOptional(request.Description) ?? companyName ?? string.Empty;
            invoice.Amount = request.Amount;
            invoice.Currency = NormalizeCurrency(request.Currency);
            invoice.InvoiceDate = request.InvoiceDate;
            invoice.DueDays = request.DueDays;
            invoice.PaymentDate = request.PaymentDate;
            invoice.Status = request.Status.Trim().ToLowerInvariant();
            invoice.InvoiceIssued = request.InvoiceIssued;
            invoice.InvoiceNumber = request.InvoiceIssued
                ? NormalizeOptional(request.InvoiceNumber)
                : null;

            db.ChangeTracker.DetectChanges();
            var changedFields = db.Entry(invoice).Properties
                .Where(property => property.IsModified).Select(property => property.Metadata.Name).ToArray();
            if (changedFields.Length > 0)
                access.Audit(principal, "expense.update", invoice.Id,
                    new { invoice.CompanyId, invoice.InvoiceNumber, ChangedFields = changedFields },
                    workOrderNumber: invoice.WorkOrderNumber);
            await db.SaveChangesAsync(cancellationToken);

            return Results.NoContent();
        })
        .RequireAuthorization(AuthPolicies.AuthenticatedUser)
        .WithTags("Finance")
        .WithName("UpdateExpenseInvoice").RequireAuthorization(Permissions.ExpensesEdit);

        app.MapPatch("/api/expense-invoices/{id:guid}/archive", async (
            Guid id,
            DnaKalipDbContext db,
            ClaimsPrincipal principal,
            AccessService access,
            CancellationToken cancellationToken) =>
        {
            var invoice = await db.ExpenseInvoices
                .FirstOrDefaultAsync(
                    item => item.Id == id,
                    cancellationToken);

            if (invoice is null)
            {
                return Results.NotFound();
            }

            if (!invoice.IsArchived)
            {
                invoice.IsArchived = true;
                invoice.ArchivedAt = DateTimeOffset.UtcNow;

                access.Audit(principal, "expense.archive", invoice.Id,
                    new { invoice.CompanyId, invoice.InvoiceNumber }, workOrderNumber: invoice.WorkOrderNumber);
                await db.SaveChangesAsync(cancellationToken);
            }

            return Results.NoContent();
        })
        .RequireAuthorization(AuthPolicies.AuthenticatedUser)
        .WithTags("Finance")
        .WithName("ArchiveExpenseInvoice").RequireAuthorization(Permissions.ExpensesEdit);

        return app;
    }

    private static Dictionary<string, string[]> ValidatePaymentTrackingRequest(
        UpdatePaymentTrackingRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var status = request.Status?.Trim().ToLowerInvariant();

        if (status is not (PaymentStatuses.Paid or PaymentStatuses.Pending))
        {
            errors["status"] = ["Durum paid veya pending olmalıdır."];
        }

        if (request.DueDaysOverride is < 0)
        {
            errors["dueDaysOverride"] = ["Vade negatif olamaz."];
        }

        if (request.InvoiceIssued.HasValue)
        {
            AddInvoiceValidationErrors(
                errors,
                request.InvoiceIssued.Value,
                request.InvoiceNumber);
        }

        return errors;
    }

    private static async Task<ExpenseType?> ValidateExpenseTypeAsync(
        DnaKalipDbContext db, int? expenseTypeId, Dictionary<string, string[]> errors,
        CancellationToken cancellationToken)
    {
        var expenseType = expenseTypeId.HasValue
            ? await db.ExpenseTypes.AsNoTracking().FirstOrDefaultAsync(type => type.Id == expenseTypeId, cancellationToken)
            : null;
        if (expenseType is null)
            errors["expenseTypeId"] = ["Geçerli bir gider türü seçin."];
        return expenseType;
    }

    private static Dictionary<string, string[]> ValidateExpenseInvoiceRequest(
        Guid? companyId,
        string? description,
        decimal amount,
        string? currencyValue,
        int dueDays,
        string? statusValue,
        bool invoiceIssued,
        string? invoiceNumber)
    {
        var errors = new Dictionary<string, string[]>();
        var currency = currencyValue?.Trim().ToUpperInvariant();
        var status = statusValue?.Trim().ToLowerInvariant();

        if (companyId is null)
        {
            errors["companyId"] = ["Firma seçimi zorunludur."];
        }

        if (amount < 0)
        {
            errors["amount"] = ["Tutar negatif olamaz."];
        }

        if (currency is not (Currencies.Try or Currencies.Eur or Currencies.Usd or Currencies.LegacyTry))
        {
            errors["currency"] = ["Para birimi TRY, EUR veya USD olmalıdır."];
        }

        if (dueDays < 0)
        {
            errors["dueDays"] = ["Vade negatif olamaz."];
        }

        if (status is not (PaymentStatuses.Paid or PaymentStatuses.Pending))
        {
            errors["status"] = ["Durum paid veya pending olmalıdır."];
        }

        AddInvoiceValidationErrors(errors, invoiceIssued, invoiceNumber);

        return errors;
    }

    private static async Task AddCompanyValidationErrorsAsync(
        DnaKalipDbContext db,
        Dictionary<string, string[]> errors,
        Guid? companyId,
        CancellationToken cancellationToken)
    {
        if (companyId is null || errors.ContainsKey("companyId"))
        {
            return;
        }

        var companyExists = await db.Companies
            .AnyAsync(company => company.Id == companyId.Value, cancellationToken);

        if (!companyExists)
        {
            errors["companyId"] = ["Seçilen firma bulunamadı."];
        }
    }

    private static async Task<string?> GetCompanyNameAsync(
        DnaKalipDbContext db,
        Guid companyId,
        CancellationToken cancellationToken)
    {
        return await db.Companies
            .Where(company => company.Id == companyId)
            .Select(company => company.Name)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static void AddInvoiceValidationErrors(
        Dictionary<string, string[]> errors,
        bool invoiceIssued,
        string? invoiceNumber)
    {
        if (invoiceIssued && string.IsNullOrWhiteSpace(invoiceNumber))
        {
            errors["invoiceNumber"] = ["Fatura kesildiyse fatura no zorunludur."];
            return;
        }

        if (invoiceNumber?.Trim().Length > 100)
        {
            errors["invoiceNumber"] = ["Fatura no en fazla 100 karakter olabilir."];
        }
    }

    private static Dictionary<string, string[]> ValidateExchangeRateRequest(
        string currency,
        UpsertExchangeRateRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (currency is not (Currencies.Eur or Currencies.Usd))
        {
            errors["currency"] = ["Sadece EUR ve USD kuru güncellenebilir. TRY temel para birimidir."];
        }

        if (request.RateToTry <= 0)
        {
            errors["rateToTry"] = ["Kur değeri sıfırdan büyük olmalıdır."];
        }

        return errors;
    }

    private static FinanceRowStatus GetStatus(
        string paymentStatus,
        DateOnly? targetDate,
        DateOnly today)
    {
        if (paymentStatus == PaymentStatuses.Paid)
        {
            return new FinanceRowStatus(
                FinanceStatusKeys.Paid,
                FinanceStatusLabels.Paid,
                null);
        }

        if (!targetDate.HasValue)
        {
            return new FinanceRowStatus(
                FinanceStatusKeys.Pending,
                FinanceStatusLabels.Pending,
                null);
        }

        var daysUntilDue = targetDate.Value.DayNumber - today.DayNumber;

        if (daysUntilDue < 0)
        {
            return new FinanceRowStatus(
                FinanceStatusKeys.Overdue,
                FinanceStatusLabels.Overdue,
                daysUntilDue);
        }

        if (daysUntilDue <= ApproachingDueDays)
        {
            return new FinanceRowStatus(
                FinanceStatusKeys.Approaching,
                FinanceStatusLabels.Approaching,
                daysUntilDue);
        }

        return new FinanceRowStatus(
            FinanceStatusKeys.Pending,
            FinanceStatusLabels.Pending,
            daysUntilDue);
    }

    private static string NormalizeCurrency(string? currency)
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency)
            ? Currencies.Try
            : currency.Trim().ToUpperInvariant();

        return normalizedCurrency == Currencies.LegacyTry
            ? Currencies.Try
            : normalizedCurrency;
    }

    private static string NormalizeExchangeRateType(string? exchangeRateType)
    {
        var normalizedType = string.IsNullOrWhiteSpace(exchangeRateType)
            ? string.Empty
            : exchangeRateType.Trim().ToLowerInvariant();

        return normalizedType switch
        {
            ExchangeRateTypes.FixedTurkish => ExchangeRateTypes.Fixed,
            ExchangeRateTypes.CurrentTurkish or ExchangeRateTypes.CurrentTurkishWithAccent =>
                ExchangeRateTypes.Current,
            _ => normalizedType,
        };
    }

    private static string NormalizeDisplayValue(
        string? value,
        string fallback = "-")
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private static DateOnly GetTcmbEffectiveDate(XDocument document)
    {
        var rawDate =
            document.Root?.Attribute("Date")?.Value ??
            document.Root?.Attribute("Tarih")?.Value;

        if (DateOnly.TryParseExact(
                rawDate,
                ["MM/dd/yyyy", "dd.MM.yyyy"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var effectiveDate))
        {
            return effectiveDate;
        }

        return DateOnly.FromDateTime(DateTime.UtcNow);
    }

    private static decimal GetTcmbSellingRate(XDocument document, string currency)
    {
        var currencyNode = document.Root?
            .Elements("Currency")
            .FirstOrDefault(node =>
                string.Equals(
                    node.Attribute("CurrencyCode")?.Value,
                    currency,
                    StringComparison.OrdinalIgnoreCase));

        if (currencyNode is null)
        {
            throw new InvalidOperationException($"{currency} kuru TCMB yanıtında bulunamadı.");
        }

        var rateText =
            currencyNode.Element("ForexSelling")?.Value ??
            currencyNode.Element("BanknoteSelling")?.Value;

        if (!decimal.TryParse(
                rateText,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var rate) || rate <= 0)
        {
            throw new InvalidOperationException($"{currency} kuru TCMB yanıtından okunamadı.");
        }

        return rate;
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private sealed record FinanceRowStatus(
        string StatusKey,
        string Status,
        int? DaysUntilDue);
}
