using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class ProcedureConfiguration : IEntityTypeConfiguration<Procedure>
{
    public void Configure(EntityTypeBuilder<Procedure> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
        builder.Property(p => p.Price).HasPrecision(12, 2);
        builder.HasIndex(p => new { p.ClinicId, p.Code }).IsUnique();
    }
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
