using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DnaKalip.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectInvoiceCostClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProjectCostKind",
                table: "ExpenseInvoices",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupplierContractId",
                table: "ExpenseInvoices",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseInvoices_SupplierContractId",
                table: "ExpenseInvoices",
                column: "SupplierContractId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExpenseInvoices_ProjectCost",
                table: "ExpenseInvoices",
                sql: "([ProjectCostKind] IS NULL AND [SupplierContractId] IS NULL) OR ([ProjectId] IS NOT NULL AND [ProjectCostKind] IS NOT NULL AND (([ProjectCostKind] = 'independent' AND [SupplierContractId] IS NULL) OR ([ProjectCostKind] = 'contract' AND [SupplierContractId] IS NOT NULL)))");

            migrationBuilder.AddForeignKey(
                name: "FK_ExpenseInvoices_Contracts_SupplierContractId",
                table: "ExpenseInvoices",
                column: "SupplierContractId",
                principalTable: "Contracts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExpenseInvoices_Contracts_SupplierContractId",
                table: "ExpenseInvoices");

            migrationBuilder.DropIndex(
                name: "IX_ExpenseInvoices_SupplierContractId",
                table: "ExpenseInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExpenseInvoices_ProjectCost",
                table: "ExpenseInvoices");

            migrationBuilder.DropColumn(
                name: "ProjectCostKind",
                table: "ExpenseInvoices");

            migrationBuilder.DropColumn(
                name: "SupplierContractId",
                table: "ExpenseInvoices");
        }
    }
}
