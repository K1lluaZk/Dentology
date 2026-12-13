using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class ProcedureConfiguration : IEntityTypeConfiguration<Procedure>
{
    public void Configure(EntityTypeBuilder<Procedure> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
        builder.Property(p => p.Price).HasPrecision(12, 2);
        builder.Property(p => p.Category).HasConversion<string>().HasMaxLength(24);
        builder.Property(p => p.ChargeUnit).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(p => new { p.ClinicId, p.Code }).IsUnique();

        // Branch prices belong to the procedure: saving it replaces them.
        builder.OwnsMany(p => p.BranchPrices, price =>
        {
            price.ToTable("ProcedureBranchPrices");
            price.WithOwner().HasForeignKey("ProcedureId");
            price.HasKey("ProcedureId", nameof(ProcedureBranchPrice.BranchId));
            price.Property(p => p.Price).HasPrecision(12, 2);
            price.HasOne<Branch>().WithMany().HasForeignKey(p => p.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(p => p.BranchPrices).HasField("_branchPrices");

        // A short list of condition names ("Caries,Filling"); empty when it suggests nothing.
        builder.Property(p => p.SuggestedFor)
            .HasConversion(
                conditions => string.Join(',', conditions),
                text => SuggestedFor(text),
                new ValueComparer<IReadOnlyList<ToothCondition>>(
                    (a, b) => a!.SequenceEqual(b!),
                    list => list.Aggregate(0, (hash, c) => HashCode.Combine(hash, c)),
                    list => list.ToList()))
            .HasMaxLength(200);
    }

    private static List<ToothCondition> SuggestedFor(string text)
        => [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<ToothCondition>)];
}

internal sealed class ClinicalNoteConfiguration : IEntityTypeConfiguration<ClinicalNote>
{
    public void Configure(EntityTypeBuilder<ClinicalNote> builder)
    {
        builder.Property(n => n.Reason).HasMaxLength(ClinicalNoteContent.MaxLength);
        builder.Property(n => n.Findings).HasMaxLength(ClinicalNoteContent.MaxLength);
        builder.Property(n => n.TreatmentDone).HasMaxLength(ClinicalNoteContent.MaxLength);
        builder.Property(n => n.Status).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(n => n.IsClosed);
        builder.Ignore(n => n.Total);
        builder.Ignore(n => n.Content);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(n => n.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Patient>().WithMany().HasForeignKey(n => n.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.DentistId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => n.AppointmentId).IsUnique();
        builder.HasIndex(n => new { n.PatientId, n.CreatedAt });

        // Draft lines are value objects of the note: saving a draft replaces them.
        builder.OwnsMany(n => n.Procedures, line =>
        {
            line.ToTable("ClinicalNoteProcedures");
            line.WithOwner().HasForeignKey("ClinicalNoteId");
            line.Property<int>("Id");
            line.HasKey("Id");
            line.Property(p => p.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
            line.Property(p => p.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
            line.Property(p => p.UnitPrice).HasPrecision(12, 2);
            line.Ignore(p => p.Amount);
            line.HasOne<Procedure>().WithMany().HasForeignKey(p => p.ProcedureId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne<TreatmentPlan>().WithMany().HasForeignKey(p => p.PlanId).OnDelete(DeleteBehavior.Restrict);
            line.HasIndex(p => p.PlanItemId);
        });
        builder.Navigation(n => n.Procedures).HasField("_procedures");

        builder.HasMany(n => n.Addenda).WithOne().HasForeignKey(a => a.ClinicalNoteId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(n => n.Addenda).HasField("_addenda");
    }
}

internal sealed class ClinicalNoteAddendumConfiguration : IEntityTypeConfiguration<ClinicalNoteAddendum>
{
    public void Configure(EntityTypeBuilder<ClinicalNoteAddendum> builder)
    {
        builder.Property(a => a.Text).HasMaxLength(ClinicalNoteAddendum.TextMaxLength).IsRequired();
        builder.HasIndex(a => new { a.ClinicalNoteId, a.AddedAt });
    }
}

internal sealed class OdontogramVersionConfiguration : IEntityTypeConfiguration<OdontogramVersion>
{
    public void Configure(EntityTypeBuilder<OdontogramVersion> builder)
    {
        builder.Property(v => v.Dentition).HasConversion<string>().HasMaxLength(16);
        builder.Property(v => v.Note).HasMaxLength(OdontogramVersion.NoteMaxLength);
        builder.HasOne<Patient>().WithMany().HasForeignKey(v => v.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(v => v.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.PatientId, v.Number }).IsUnique();

        // A version's marks are part of it and never change.
        builder.OwnsMany(v => v.Marks, mark =>
        {
            mark.ToTable("OdontogramMarks");
            mark.WithOwner().HasForeignKey("OdontogramVersionId");
            mark.Property<int>("Id");
            mark.HasKey("Id");
            mark.Property(m => m.Condition).HasConversion<string>().HasMaxLength(16);
            mark.Property(m => m.Status).HasConversion<string>().HasMaxLength(16);
            mark.Property(m => m.Note).HasMaxLength(ToothMark.NoteMaxLength);
        });
        builder.Navigation(v => v.Marks).HasField("_marks");
    }
}
