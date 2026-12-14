using System.Data;
using System.Text.Json;
using DnaKalip.Api.Data;
using DnaKalip.Api.Domain;
using DnaKalip.Api.Entities;
using DnaKalip.Api.Services.Contracts;
using Microsoft.EntityFrameworkCore;

const string ExpectedDatabase = "DnaKalipDb";

var apply = args.Contains("--apply", StringComparer.Ordinal);
var contractArgument = args.SingleOrDefault(argument =>
    argument.StartsWith("--contracts=", StringComparison.Ordinal));
var requestedNumbers = contractArgument?["--contracts=".Length..]
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray()
    ?? [];

if (requestedNumbers.Length == 0)
{
    throw new ArgumentException(
        "Provide --contracts=DNA-26-TMP-001,...; default rehearses and rolls back, --apply commits.");
}

var connectionString = Environment.GetEnvironmentVariable(
    "ConnectionStrings__DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings__DefaultConnection is required.");
}

var options = new DbContextOptionsBuilder<DnaKalipDbContext>()
    .UseSqlServer(connectionString)
    .Options;
await using var db = new DnaKalipDbContext(options);
var databaseName = await db.Database
    .SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]")
    .SingleAsync();
if (!string.Equals(databaseName, ExpectedDatabase, StringComparison.Ordinal))
{
    throw new InvalidOperationException(
        $"Expected database {ExpectedDatabase}, connected to {databaseName}.");
}

await using var transaction = await db.Database.BeginTransactionAsync(
    IsolationLevel.Serializable);
var totalContractsBefore = await db.Contracts.CountAsync();
var totalMilestonesBefore = await db.ContractMilestones.CountAsync();
var totalTrackingsBefore = await db.PaymentTrackings.CountAsync();
var contracts = await db.Contracts
    .Include(contract => contract.Milestones)
        .ThenInclude(milestone => milestone.PaymentTracking)
    .Where(contract => requestedNumbers.Contains(contract.ContractNumber))
    .OrderBy(contract => contract.ContractNumber)
    .ToListAsync();
var missingNumbers = requestedNumbers
    .Except(contracts.Select(contract => contract.ContractNumber), StringComparer.OrdinalIgnoreCase)
    .ToArray();
if (missingNumbers.Length > 0)
{
    throw new InvalidOperationException(
        $"Contracts not found: {string.Join(", ", missingNumbers)}.");
}

var syncService = new ContractMilestoneSyncService();
var expectedMilestoneDelta = 0;
var expectedTrackingDelta = 0;

foreach (var contract in contracts)
{
    ValidateTarget(contract);
    var originalMilestones = contract.Milestones.ToArray();
    var originalMilestoneCount = originalMilestones.Length;
    var originalTrackingCount = originalMilestones.Count(item => item.PaymentTracking is not null);
    var originalIds = originalMilestones.Select(item => item.Id).ToHashSet();
    var originalTrackingIds = originalMilestones
        .Where(item => item.PaymentTracking is not null)
        .Select(item => item.PaymentTracking!.Id)
        .ToHashSet();
    var originalSecondTracking = originalMilestones
        .SingleOrDefault(item => item.MilestoneIndex == 1 && item.SubMilestoneIndex is null)
        ?.PaymentTracking;

    syncService.SyncFromFormData(contract);

    var removedMilestones = originalMilestones
        .Where(item => contract.Milestones.All(current => current.Id != item.Id))
        .ToArray();
    var addedMilestones = contract.Milestones
        .Where(item => !originalIds.Contains(item.Id))
        .ToArray();

    foreach (var removedMilestone in removedMilestones)
    {
        if (removedMilestone.PaymentTracking is not null)
        {
            db.Entry(removedMilestone.PaymentTracking).State = EntityState.Deleted;
        }

        db.Entry(removedMilestone).State = EntityState.Deleted;
    }

    foreach (var milestone in contract.Milestones)
    {
        if (!originalIds.Contains(milestone.Id))
        {
            milestone.ContractId = contract.Id;
            db.Entry(milestone).State = EntityState.Added;
        }

        if (milestone.PaymentTracking is not null &&
            !originalTrackingIds.Contains(milestone.PaymentTracking.Id))
        {
            milestone.PaymentTracking.ContractMilestoneId = milestone.Id;
            db.Entry(milestone.PaymentTracking).State = EntityState.Added;
        }
    }

    ValidateSplit(contract, originalSecondTracking);
    expectedMilestoneDelta += contract.Milestones.Count - originalMilestoneCount;
    expectedTrackingDelta += contract.Milestones.Count(item => item.PaymentTracking is not null) -
        originalTrackingCount;

    Console.WriteLine(
        $"PLAN {contract.ContractNumber}: molds={contract.MoldCount}, " +
        $"milestones={originalMilestones.Length}->{contract.Milestones.Count}, " +
        $"secondRows={contract.Milestones.Count(item => item.MilestoneIndex == 1)}");
}

try
{
    await db.SaveChangesAsync();
}
catch (DbUpdateConcurrencyException exception)
{
    foreach (var entry in exception.Entries)
    {
        var key = string.Join(
            ", ",
            entry.Metadata.FindPrimaryKey()!.Properties.Select(property =>
                $"{property.Name}={entry.Property(property.Name).CurrentValue}"));
        Console.Error.WriteLine(
            $"CONCURRENCY {entry.Metadata.ClrType.Name} state={entry.State} key={key}");
    }

    throw;
}
db.ChangeTracker.Clear();

var verifiedContracts = await db.Contracts
    .AsNoTracking()
    .Include(contract => contract.Milestones)
        .ThenInclude(milestone => milestone.PaymentTracking)
    .Where(contract => requestedNumbers.Contains(contract.ContractNumber))
    .OrderBy(contract => contract.ContractNumber)
    .ToListAsync();
foreach (var contract in verifiedContracts)
{
    ValidateSplit(contract, null);
}

var totalContractsAfter = await db.Contracts.CountAsync();
var totalMilestonesAfter = await db.ContractMilestones.CountAsync();
var totalTrackingsAfter = await db.PaymentTrackings.CountAsync();
if (totalContractsAfter != totalContractsBefore ||
    totalMilestonesAfter != totalMilestonesBefore + expectedMilestoneDelta ||
    totalTrackingsAfter != totalTrackingsBefore + expectedTrackingDelta)
{
    throw new InvalidOperationException(
        "Global row-count verification failed; transaction will roll back. " +
        $"Contracts expected/actual={totalContractsBefore}/{totalContractsAfter}; " +
        $"milestones expected/actual={totalMilestonesBefore + expectedMilestoneDelta}/{totalMilestonesAfter}; " +
        $"trackings expected/actual={totalTrackingsBefore + expectedTrackingDelta}/{totalTrackingsAfter}.");
}

if (apply)
{
    await transaction.CommitAsync();
}
else
{
    await transaction.RollbackAsync();
}

Console.WriteLine(
    $"PASS {databaseName}: {verifiedContracts.Count} contracts verified; " +
    $"{(apply ? "COMMITTED" : "rehearsal ROLLED BACK")}.");

static void ValidateTarget(Contract contract)
{
    if (!string.Equals(contract.ContractType, "TMP", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(contract.FinanceTab, FinanceTabs.Supplier, StringComparison.OrdinalIgnoreCase) ||
        contract.MoldCount <= 1 ||
        string.IsNullOrWhiteSpace(contract.FormDataJson))
    {
        throw new InvalidOperationException(
            $"{contract.ContractNumber} is not an eligible multi-mold TMP supplier contract.");
    }

    using var document = JsonDocument.Parse(contract.FormDataJson);
    if (!document.RootElement.TryGetProperty("supplierPaymentOption2", out var option) ||
        option.ValueKind != JsonValueKind.True)
    {
        throw new InvalidOperationException(
            $"{contract.ContractNumber} does not use supplier payment option 2.");
    }
}

static void ValidateSplit(
    Contract contract,
    PaymentTracking? originalSecondTracking)
{
    foreach (var milestoneIndex in new[] { 0, 1 })
    {
        var rows = contract.Milestones
            .Where(item => item.MilestoneIndex == milestoneIndex)
            .OrderBy(item => item.SubMilestoneIndex)
            .ToArray();
        if (rows.Length != contract.MoldCount ||
            rows.Where((item, index) =>
                item.SubMilestoneIndex != index ||
                item.TrackingKey != $"h_{milestoneIndex}_alt_{index}" ||
                item.SubMilestoneName != $"{index + 1}. Kalıp" ||
                item.PaymentTracking is null).Any())
        {
            throw new InvalidOperationException(
                $"{contract.ContractNumber} milestone {milestoneIndex} split verification failed.");
        }
    }

    var secondRows = contract.Milestones
        .Where(item => item.MilestoneIndex == 1)
        .ToArray();
    var expectedSecondAmount = decimal.Round(
        contract.TotalAmount * 0.40m,
        2,
        MidpointRounding.AwayFromZero);
    if (secondRows.Sum(item => item.Amount) != expectedSecondAmount)
    {
        throw new InvalidOperationException(
            $"{contract.ContractNumber} second milestone total does not equal {expectedSecondAmount}.");
    }

    if (originalSecondTracking is not null && HasMeaningfulTracking(originalSecondTracking) &&
        secondRows.Any(item => !TrackingEquals(item.PaymentTracking!, originalSecondTracking)))
    {
        throw new InvalidOperationException(
            $"{contract.ContractNumber} second milestone tracking was not preserved.");
    }
}

static bool HasMeaningfulTracking(PaymentTracking tracking) =>
    tracking.Status == PaymentStatuses.Paid ||
    tracking.ApprovalDate.HasValue ||
    tracking.PaymentDate.HasValue ||
    tracking.DueDaysOverride.HasValue ||
    tracking.InvoiceIssued ||
    !string.IsNullOrWhiteSpace(tracking.InvoiceNumber);

static bool TrackingEquals(PaymentTracking actual, PaymentTracking expected) =>
    actual.ApprovalDate == expected.ApprovalDate &&
    actual.PaymentDate == expected.PaymentDate &&
    actual.Status == expected.Status &&
    actual.DueDaysOverride == expected.DueDaysOverride &&
    actual.InvoiceIssued == expected.InvoiceIssued &&
    actual.InvoiceNumber == expected.InvoiceNumber &&
    actual.CreatedAt == expected.CreatedAt;
