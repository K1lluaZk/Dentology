using Dentology.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.Property(p => p.FirstName).HasMaxLength(100).IsRequired();
        builder.Property(p => p.LastName).HasMaxLength(100).IsRequired();
        builder.Property(p => p.SearchName).HasMaxLength(201).IsRequired();
        builder.Property(p => p.NationalId).HasMaxLength(NationalId.Length);
        builder.Property(p => p.Phone).HasMaxLength(PhoneNumber.Length);
        builder.Property(p => p.Email).HasMaxLength(256);
        builder.Property(p => p.Address).HasMaxLength(500);
        builder.Property(p => p.Sex).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(p => p.FullName);
        builder.Ignore(p => p.CurrentInsurance);

        builder.OwnsOne(p => p.EmergencyContact, contact =>
        {
            contact.Property(c => c.Name).HasColumnName("EmergencyContactName").HasMaxLength(200);
            contact.Property(c => c.Relationship).HasColumnName("EmergencyContactRelationship").HasMaxLength(50);
            contact.Property(c => c.Phone).HasColumnName("EmergencyContactPhone").HasMaxLength(PhoneNumber.Length);
        });

        builder.HasMany(p => p.Insurances).WithOne().HasForeignKey(i => i.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(p => p.Insurances).UsePropertyAccessMode(PropertyAccessMode.Field);

        // One clinical record number and one cédula per patient within a clinic.
        builder.HasIndex(p => new { p.ClinicId, p.RecordNumber }).IsUnique();
        builder.HasIndex(p => new { p.ClinicId, p.NationalId }).IsUnique().HasFilter("\"NationalId\" IS NOT NULL");
        builder.HasIndex(p => new { p.ClinicId, p.SearchName });
        builder.HasIndex(p => new { p.ClinicId, p.Phone });
    }
}
