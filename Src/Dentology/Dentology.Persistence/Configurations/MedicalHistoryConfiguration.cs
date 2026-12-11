using Dentology.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class MedicalHistoryConfiguration : IEntityTypeConfiguration<MedicalHistory>
{
    public void Configure(EntityTypeBuilder<MedicalHistory> builder)
    {
        builder.ToTable("MedicalHistories");
        builder.Property(h => h.Diseases).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Property(h => h.Medications).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Property(h => h.Allergies).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Property(h => h.Surgeries).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Property(h => h.Habits).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Property(h => h.Notes).HasMaxLength(MedicalHistoryContent.MaxLength);
        builder.Ignore(h => h.Content);
        builder.HasOne<Patient>().WithMany().HasForeignKey(h => h.PatientId).OnDelete(DeleteBehavior.Restrict);

        // Two people saving at once cannot both create the same version.
        builder.HasIndex(h => new { h.PatientId, h.Version }).IsUnique();
    }
}
