using Dentology.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class MedicalAlertConfiguration : IEntityTypeConfiguration<MedicalAlert>
{
    public void Configure(EntityTypeBuilder<MedicalAlert> builder)
    {
        builder.Property(a => a.Description).HasMaxLength(MedicalAlert.DescriptionMaxLength).IsRequired();
        builder.Property(a => a.Severity).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.DeactivatedBy).HasMaxLength(64);
        builder.Property(a => a.DeactivationReason).HasMaxLength(MedicalAlert.ReasonMaxLength);
        builder.Ignore(a => a.IsActive);
        builder.HasOne<Patient>().WithMany().HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.ClinicId, a.PatientId, a.DeactivatedAt });
    }
}
