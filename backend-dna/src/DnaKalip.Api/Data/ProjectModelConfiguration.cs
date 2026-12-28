using DnaKalip.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace DnaKalip.Api.Data;

internal static class ProjectModelConfiguration
{
    internal static void ConfigureProjects(this ModelBuilder model)
    {
        model.Entity<Project>(entity =>
        {
            entity.Property(p => p.WorkOrderNumber).HasMaxLength(50).IsRequired();
            entity.Property(p => p.ProjectCode).HasMaxLength(50);
            entity.Property(p => p.RfqNumber).HasMaxLength(100);
            entity.Property(p => p.Version).IsRowVersion();
            entity.HasIndex(p => p.WorkOrderNumber).IsUnique();
            entity.HasIndex(p => new { p.CustomerId, p.RfqNumber });
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_Projects_WorkOrderNumber", "LEN(LTRIM(RTRIM([WorkOrderNumber]))) > 0"));
            entity.HasOne<Company>().WithMany().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Company>().WithMany().HasForeignKey(p => p.EndCustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ProjectType>().WithMany().HasForeignKey(p => p.ProjectTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ProjectReference>(entity =>
        {
            entity.Property(r => r.ReferenceNumber).HasMaxLength(150).IsRequired();
            entity.HasIndex(r => new { r.ProjectId, r.ReferenceNumber }).IsUnique();
            entity.HasOne<Project>().WithMany(p => p.References).HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ProjectMold>(entity =>
        {
            entity.HasIndex(m => new { m.ProjectId, m.Number }).IsUnique();
            entity.ToTable(table => table.HasCheckConstraint("CK_ProjectMolds_Number", "[Number] > 0"));
            entity.HasOne<Project>().WithMany(p => p.Molds).HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ProjectMoldOperation>(entity =>
        {
            entity.HasIndex(o => new { o.ProjectMoldId, o.Number }).IsUnique();
            entity.ToTable(table => table.HasCheckConstraint("CK_ProjectMoldOperations_Number", "[Number] > 0"));
            entity.HasOne<ProjectMold>().WithMany(m => m.Operations).HasForeignKey(o => o.ProjectMoldId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<OperationType>().WithMany().HasForeignKey(o => o.OperationTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ProjectMoldSupplier>(entity =>
        {
            entity.HasOne<ProjectType>().WithMany().HasForeignKey(s => s.ContractTypeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(s => new { s.ProjectMoldId, s.CompanyId }).IsUnique().HasFilter("[CompanyId] IS NOT NULL");
            entity.HasIndex(s => s.ProjectMoldId).IsUnique().HasFilter("[IsInHouse] = 1");
            entity.ToTable(table => table.HasCheckConstraint("CK_ProjectMoldSuppliers_Source",
                "([IsInHouse] = 1 AND [CompanyId] IS NULL) OR ([IsInHouse] = 0 AND [CompanyId] IS NOT NULL)"));
            entity.HasOne(s => s.Mold).WithMany(m => m.Suppliers).HasForeignKey(s => s.ProjectMoldId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Company>().WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ProjectType>(entity =>
        {
            entity.Property(t => t.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(t => t.Name).IsUnique();
            entity.HasData(new ProjectType { Id = 1, Name = "OFF-TOOL" },
                new ProjectType { Id = 2, Name = "MAP0" },
                new ProjectType { Id = 3, Name = "FASON" },
                new ProjectType { Id = 4, Name = "TASARIM" },
                new ProjectType { Id = 5, Name = "REVİZYON" });
        });

        model.Entity<OperationType>(entity =>
        {
            entity.Property(t => t.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(t => t.Name).IsUnique();
            entity.HasData(new OperationType { Id = 1, Name = "ÇEKME" },
                new OperationType { Id = 2, Name = "ÇEVRE KESME" },
                new OperationType { Id = 3, Name = "AÇINIM KESME" },
                new OperationType { Id = 4, Name = "DELME" },
                new OperationType { Id = 5, Name = "KAMLI DELME" },
                new OperationType { Id = 6, Name = "KAMLI KESME" },
                new OperationType { Id = 7, Name = "BÜKME" },
                new OperationType { Id = 8, Name = "KAMLI BÜKME" },
                new OperationType { Id = 9, Name = "KALİBRE" },
                new OperationType { Id = 10, Name = "DİŞ ÇEKME" });
        });

        model.Entity<Contract>().HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ContractMoldCoverage>(entity =>
        {
            entity.ToTable("ContractMoldCoverage");
            entity.HasKey(link => new { link.ContractId, link.ProjectMoldSupplierId });
            entity.HasOne<Contract>().WithMany(c => c.MoldCoverage).HasForeignKey(link => link.ContractId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(link => link.SupplierAssignment).WithMany().HasForeignKey(link => link.ProjectMoldSupplierId)
                .HasConstraintName("FK_ContractMoldCoverage_SupplierAssignment").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ExpenseInvoice>().HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ProjectFinanceOverride>(entity =>
        {
            entity.ToTable("ProjectFinanceOverrides");
            entity.HasKey(o => new { o.ProjectId, o.Kind });
            entity.Property(o => o.Kind).HasMaxLength(20);
            entity.Property(o => o.AmountTry).HasPrecision(18, 2);
            entity.Property(o => o.Reason).HasMaxLength(500).IsRequired();
            entity.HasOne<Project>().WithMany().HasForeignKey(o => o.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
