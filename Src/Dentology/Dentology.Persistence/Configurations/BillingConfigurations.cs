using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class ChargeConfiguration : IEntityTypeConfiguration<Charge>
{
    public void Configure(EntityTypeBuilder<Charge> builder)
    {
        builder.Property(c => c.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
        builder.Property(c => c.UnitPrice).HasPrecision(12, 2);
        builder.Property(c => c.Amount).HasPrecision(12, 2);
        builder.Property(c => c.PaidAmount).HasPrecision(12, 2);
        builder.Ignore(c => c.Balance);
        builder.Ignore(c => c.IsPaid);
        builder.HasOne<Patient>().WithMany().HasForeignKey(c => c.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(c => c.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ClinicalNote>().WithMany().HasForeignKey(c => c.ClinicalNoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Procedure>().WithMany().HasForeignKey(c => c.ProcedureId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.PatientId, c.ChargedAt });
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.Property(p => p.Amount).HasPrecision(12, 2);
        builder.Property(p => p.BalanceAfter).HasPrecision(12, 2);
        builder.Property(p => p.Method).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.Reference).HasMaxLength(Payment.MaxReferenceLength);
        builder.Property(p => p.Note).HasMaxLength(Payment.MaxNoteLength);
        builder.HasOne<Patient>().WithMany().HasForeignKey(p => p.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashSession>().WithMany().HasForeignKey(p => p.CashSessionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(p => p.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.ClinicId, p.Number }).IsUnique();
        builder.HasIndex(p => new { p.PatientId, p.PaidAt });
        builder.HasIndex(p => p.CashSessionId);
        builder.OwnsMany(p => p.Allocations, allocation =>
        {
            allocation.ToTable("PaymentAllocations");
            allocation.WithOwner().HasForeignKey("PaymentId");
            allocation.Property<int>("Id");
            allocation.HasKey("Id");
            allocation.Property(a => a.Amount).HasPrecision(12, 2);
            allocation.HasOne<Charge>().WithMany().HasForeignKey(a => a.ChargeId).OnDelete(DeleteBehavior.Restrict);
            allocation.HasIndex(a => a.ChargeId);
        });
        builder.Navigation(p => p.Allocations).HasField("_allocations").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CashSessionConfiguration : IEntityTypeConfiguration<CashSession>
{
    public void Configure(EntityTypeBuilder<CashSession> builder)
    {
        builder.Property(s => s.OpeningFloat).HasPrecision(12, 2);
        builder.Property(s => s.ExpectedCash).HasPrecision(12, 2);
        builder.Property(s => s.CountedCash).HasPrecision(12, 2);
        builder.Property(s => s.Notes).HasMaxLength(CashSession.MaxNotesLength);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(s => s.IsOpen);
        builder.Ignore(s => s.Difference);
        builder.HasOne<Branch>().WithMany().HasForeignKey(s => s.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.OpenedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.ClosedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.BranchId, s.Status });
    }
}
