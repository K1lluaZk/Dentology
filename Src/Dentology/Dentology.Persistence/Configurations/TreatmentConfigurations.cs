using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class TreatmentPlanConfiguration : IEntityTypeConfiguration<TreatmentPlan>
{
    public void Configure(EntityTypeBuilder<TreatmentPlan> builder)
    {
        builder.Property(p => p.Title).HasMaxLength(TreatmentPlan.TitleMaxLength);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(p => p.DecisionNote).HasMaxLength(TreatmentPlan.DecisionNoteMaxLength);
        builder.Ignore(p => p.IsDraft);
        builder.Ignore(p => p.IsOpen);
        builder.Ignore(p => p.Total);
        builder.Ignore(p => p.ApprovedTotal);
        builder.HasOne<Patient>().WithMany().HasForeignKey(p => p.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.DentistId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(p => p.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.ClinicId, p.Number }).IsUnique();
        builder.HasIndex(p => new { p.PatientId, p.CreatedAt });

        // Phases and items are part of the plan: saving a draft replaces them; a decided plan never changes.
        builder.OwnsMany(p => p.Phases, phase =>
        {
            phase.ToTable("TreatmentPhases");
            phase.WithOwner().HasForeignKey("TreatmentPlanId");
            phase.HasKey("TreatmentPlanId", nameof(TreatmentPhase.Number));
            phase.Property(p => p.Number).ValueGeneratedNever();
            phase.Property(p => p.Name).HasMaxLength(TreatmentPhase.NameMaxLength);
        });
        builder.Navigation(p => p.Phases).HasField("_phases");

        builder.OwnsMany(p => p.Items, item =>
        {
            item.ToTable("TreatmentPlanItems");
            item.WithOwner().HasForeignKey("TreatmentPlanId");
            item.HasKey(i => i.Id);
            item.Property(i => i.Id).ValueGeneratedNever();
            item.Property(i => i.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
            item.Property(i => i.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
            item.Property(i => i.UnitPrice).HasPrecision(12, 2);
            item.Property(i => i.Note).HasMaxLength(TreatmentPlanItem.NoteMaxLength);
            item.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
            item.Ignore(i => i.Amount);
            item.HasOne<Procedure>().WithMany().HasForeignKey(i => i.ProcedureId).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<Appointment>().WithMany().HasForeignKey(i => i.DoneInAppointmentId).OnDelete(DeleteBehavior.Restrict);
            item.Ignore(i => i.IsAccepted);
        });
        builder.Navigation(p => p.Items).HasField("_items");
    }
}
