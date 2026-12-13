using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dentology.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlanProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "TreatmentPlans",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DoneAt",
                table: "TreatmentPlanItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DoneInAppointmentId",
                table: "TreatmentPlanItems",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PlanId",
                table: "ClinicalNoteProcedures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PlanItemId",
                table: "ClinicalNoteProcedures",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PlanNumber",
                table: "ClinicalNoteProcedures",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TreatmentPlanItems_DoneInAppointmentId",
                table: "TreatmentPlanItems",
                column: "DoneInAppointmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicalNoteProcedures_PlanId",
                table: "ClinicalNoteProcedures",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_ClinicalNoteProcedures_PlanItemId",
                table: "ClinicalNoteProcedures",
                column: "PlanItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_ClinicalNoteProcedures_TreatmentPlans_PlanId",
                table: "ClinicalNoteProcedures",
                column: "PlanId",
                principalTable: "TreatmentPlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TreatmentPlanItems_Appointments_DoneInAppointmentId",
                table: "TreatmentPlanItems",
                column: "DoneInAppointmentId",
                principalTable: "Appointments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClinicalNoteProcedures_TreatmentPlans_PlanId",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropForeignKey(
                name: "FK_TreatmentPlanItems_Appointments_DoneInAppointmentId",
                table: "TreatmentPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_TreatmentPlanItems_DoneInAppointmentId",
                table: "TreatmentPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_ClinicalNoteProcedures_PlanId",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropIndex(
                name: "IX_ClinicalNoteProcedures_PlanItemId",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "TreatmentPlans");

            migrationBuilder.DropColumn(
                name: "DoneAt",
                table: "TreatmentPlanItems");

            migrationBuilder.DropColumn(
                name: "DoneInAppointmentId",
                table: "TreatmentPlanItems");

            migrationBuilder.DropColumn(
                name: "PlanId",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropColumn(
                name: "PlanItemId",
                table: "ClinicalNoteProcedures");

            migrationBuilder.DropColumn(
                name: "PlanNumber",
                table: "ClinicalNoteProcedures");
        }
    }
}
