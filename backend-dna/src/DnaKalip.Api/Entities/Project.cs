namespace DnaKalip.Api.Entities;

public class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string WorkOrderNumber { get; set; } = string.Empty;
    public string? ProjectCode { get; set; }
    public string? RfqNumber { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? EndCustomerId { get; set; }
    public int ProjectTypeId { get; set; }
    public DateOnly? PlannedStartDate { get; set; }
    public DateOnly? PlannedFirstSampleDate { get; set; }
    public DateOnly? PlannedEndDate { get; set; }
    public DateOnly? ActualStartDate { get; set; }
    public DateOnly? ActualFirstSampleDate { get; set; }
    public DateOnly? ActualEndDate { get; set; }
    public DateOnly? CompletedOn { get; set; }
    public byte[] Version { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ProjectReference> References { get; set; } = [];
    public ICollection<ProjectMold> Molds { get; set; } = [];
}

public class ProjectReference
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public byte[]? ImageData { get; set; }
}

public class ProjectMold
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectId { get; set; }
    public int Number { get; set; }
    public DateOnly? PlannedStartDate { get; set; }
    public DateOnly? PlannedEndDate { get; set; }
    public DateOnly? ActualStartDate { get; set; }
    public ICollection<ProjectMoldOperation> Operations { get; set; } = [];
    public ICollection<ProjectMoldSupplier> Suppliers { get; set; } = [];
}

public class ProjectMoldOperation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectMoldId { get; set; }
    public int Number { get; set; }
    public int OperationTypeId { get; set; }
}

public class ProjectMoldSupplier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProjectMoldId { get; set; }
    public ProjectMold Mold { get; set; } = null!;
    public int? ContractTypeId { get; set; }
    public Guid? CompanyId { get; set; }
    public bool IsInHouse { get; set; }
}

public class ProjectType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class OperationType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
