namespace DnaKalip.Api.Entities;

public class ProjectFinanceOverride
{
    public Guid ProjectId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public decimal AmountTry { get; set; }
    public string Reason { get; set; } = string.Empty;
}
