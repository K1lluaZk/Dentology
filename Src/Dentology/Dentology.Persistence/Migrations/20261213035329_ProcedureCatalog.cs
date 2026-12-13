using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dentology.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcedureCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing procedures keep today's behaviour: general (tooth optional, free quantity), category "Other".
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Procedures",
                type: "TEXT",
                maxLength: 24,
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.AddColumn<string>(
                name: "ChargeUnit",
                table: "Procedures",
                type: "TEXT",
                maxLength: 16,
                nullable: false,
                defaultValue: "General");

            migrationBuilder.AddColumn<int>(
                name: "Surfaces",
                table: "ClinicalNoteProcedures",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Surfaces",
                table: "Charges",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ProcedureBranchPrices",
                columns: table => new
                {
                    BranchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProcedureId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Price = table.Column<decimal>(type: "TEXT", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcedureBranchPrices", x => new { x.ProcedureId, x.BranchId });
                    table.ForeignKey(
                        name: "FK_ProcedureBranchPrices_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProcedureBranchPrices_Procedures_ProcedureId",
                        column: x => x.ProcedureId,
                        principalTable: "Procedures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureBranchPrices_BranchId",
                table: "ProcedureBranchPrices",
                column: "BranchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProcedureBranchPrices");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Procedures");

            migrationBuilder.DropColumn(
                name: "ChargeUnit",
                table: "Procedures");

            migrationBuilder.DropColumn(
                name: "Surfaces",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropColumn(
                name: "Surfaces",
                table: "Charges");
        }
    }
}
