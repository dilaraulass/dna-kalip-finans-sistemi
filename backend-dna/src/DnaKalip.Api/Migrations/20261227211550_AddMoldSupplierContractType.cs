using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DnaKalip.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMoldSupplierContractType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ContractTypeId",
                table: "ProjectMoldSuppliers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMoldSuppliers_ContractTypeId",
                table: "ProjectMoldSuppliers",
                column: "ContractTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectMoldSuppliers_ProjectTypes_ContractTypeId",
                table: "ProjectMoldSuppliers",
                column: "ContractTypeId",
                principalTable: "ProjectTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProjectMoldSuppliers_ProjectTypes_ContractTypeId",
                table: "ProjectMoldSuppliers");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMoldSuppliers_ContractTypeId",
                table: "ProjectMoldSuppliers");

            migrationBuilder.DropColumn(
                name: "ContractTypeId",
                table: "ProjectMoldSuppliers");
        }
    }
}
