namespace DnaKalip.Api.Entities;

public class Contract
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ContractNumber { get; set; } = string.Empty;
    public string WorkflowStatus { get; set; } = "active";
    public Guid? CreatedByUserId { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public string? ReturnReason { get; set; }
    public byte[] Version { get; set; } = [];
    public string FinanceTab { get; set; } = string.Empty;
    public string? ContractType { get; set; }
    public int? ContractYear { get; set; }
    public string? ContractNumberSuffix { get; set; }
    public string? ProjectNumber { get; set; }
    public DateOnly? ContractDate { get; set; }
    public Guid? CompanyId { get; set; }
    public string? CustomerProject { get; set; }
    public string? WorkOrderNumber { get; set; }
    public Guid? ProjectId { get; set; }
    public string? ReferenceNumber { get; set; }
    public string? PartName { get; set; }
    public int MoldCount { get; set; } = 1;
    public decimal TotalAmount { get; set; }
    public string Currency { get; set; } = "EUR";
    public string? ExchangeRateType { get; set; }
    public decimal? FixedExchangeRate { get; set; }
    public string? FormDataJson { get; set; }
    public bool InvoiceIssued { get; set; }
    public string? InvoiceNumber { get; set; }
    public bool InvoiceDataConflict { get; set; }
    public bool IsArchived { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Company? Company { get; set; }
    public ICollection<ContractMilestone> Milestones { get; set; } = [];
    public ICollection<ContractMoldCoverage> MoldCoverage { get; set; } = [];
}

public class ContractMoldCoverage
{
    public Guid ContractId { get; set; }
    public Guid ProjectMoldSupplierId { get; set; }
    public ProjectMoldSupplier SupplierAssignment { get; set; } = null!;
}
