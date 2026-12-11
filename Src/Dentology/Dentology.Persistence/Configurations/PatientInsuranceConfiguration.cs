using Dentology.Domain.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class PatientInsuranceConfiguration : IEntityTypeConfiguration<PatientInsurance>
{
    public void Configure(EntityTypeBuilder<PatientInsurance> builder)
    {
        builder.Property(i => i.PolicyNumber).HasMaxLength(50);
        builder.Ignore(i => i.IsCurrent);
        builder.HasOne(i => i.InsuranceProvider).WithMany().HasForeignKey(i => i.InsuranceProviderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => new { i.ClinicId, i.InsuranceProviderId });
    }
}
