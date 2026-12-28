namespace DnaKalip.Api.Dtos.Projects;

public sealed record SaveProjectRequest(
    string? WorkOrderNumber,
    Guid CustomerId,
    Guid? EndCustomerId,
    int ProjectTypeId,
    string? ProjectCode = null,
    string? RfqNumber = null,
    DateOnly? PlannedStartDate = null,
    DateOnly? PlannedFirstSampleDate = null,
    DateOnly? PlannedEndDate = null,
    DateOnly? ActualStartDate = null,
    DateOnly? ActualFirstSampleDate = null,
    DateOnly? ActualEndDate = null,
    string? Version = null,
    IReadOnlyList<SaveMoldRequest?>? Molds = null,
    IReadOnlyList<SaveProjectReferenceRequest?>? References = null,
    bool? IsCompleted = null,
    DateOnly? CompletedOn = null);

public sealed record SaveProjectReferenceRequest(string? ReferenceNumber, string? Image);

public sealed record SaveMoldRequest(
    int Number,
    DateOnly? PlannedStartDate,
    DateOnly? PlannedEndDate,
    DateOnly? ActualStartDate,
    IReadOnlyList<SaveOperationRequest?>? Operations,
    IReadOnlyList<SaveSupplierRequest?>? Suppliers);

public sealed record SaveOperationRequest(int Number, int OperationTypeId);
public sealed record SaveSupplierRequest(Guid? CompanyId, bool IsInHouse, int? ContractTypeId = null);
