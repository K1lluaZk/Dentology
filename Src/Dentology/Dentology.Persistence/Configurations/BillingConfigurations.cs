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
        builder.HasOne<Invoice>().WithMany().HasForeignKey(c => c.InvoiceId).OnDelete(DeleteBehavior.Restrict);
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
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.VoidReason).HasMaxLength(Payment.MaxVoidReasonLength);
        builder.Ignore(p => p.IsVoided);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.VoidedBy).OnDelete(DeleteBehavior.Restrict);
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
        builder.HasIndex(s => new { s.OpenedBy, s.Status });
    }
}

internal sealed class FiscalSequenceConfiguration : IEntityTypeConfiguration<FiscalSequence>
{
    public void Configure(EntityTypeBuilder<FiscalSequence> builder)
    {
        builder.Property(s => s.Type).HasConversion<string>().HasMaxLength(24);
        builder.Property(s => s.Version).IsConcurrencyToken();
        builder.Ignore(s => s.Used);
        builder.Ignore(s => s.Remaining);
        builder.Ignore(s => s.IsExhausted);
        builder.HasIndex(s => new { s.ClinicId, s.Type, s.IsActive });
    }
}

internal sealed class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.Property(i => i.Type).HasConversion<string>().HasMaxLength(24);
        builder.Property(i => i.Ncf).HasMaxLength(Invoice.NcfLength).IsRequired();
        builder.Property(i => i.CustomerName).HasMaxLength(Invoice.CustomerNameMaxLength).IsRequired();
        builder.Property(i => i.CustomerTaxId).HasMaxLength(11);
        builder.Property(i => i.Total).HasPrecision(12, 2);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(i => i.VoidReason).HasMaxLength(Invoice.VoidReasonMaxLength);
        builder.Ignore(i => i.IsVoided);
        builder.HasOne<Patient>().WithMany().HasForeignKey(i => i.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(i => i.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FiscalSequence>().WithMany().HasForeignKey(i => i.FiscalSequenceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CashSession>().WithMany().HasForeignKey(i => i.CashSessionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Payment>().WithMany().HasForeignKey(i => i.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.IssuedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.VoidedBy).OnDelete(DeleteBehavior.Restrict);

        // No duplicate NCF in a clinic, even under two cashiers at once.
        builder.HasIndex(i => new { i.ClinicId, i.Ncf }).IsUnique();
        builder.HasIndex(i => new { i.PatientId, i.IssuedAt });
        builder.HasIndex(i => i.CashSessionId);
        builder.OwnsMany(i => i.Lines, line =>
        {
            line.ToTable("InvoiceLines");
            line.WithOwner().HasForeignKey("InvoiceId");
            line.Property<int>("Id");
            line.HasKey("Id");
            line.Property(l => l.Code).HasMaxLength(Procedure.CodeMaxLength).IsRequired();
            line.Property(l => l.Name).HasMaxLength(Procedure.NameMaxLength).IsRequired();
            line.Property(l => l.UnitPrice).HasPrecision(12, 2);
            line.Property(l => l.Amount).HasPrecision(12, 2);
            line.HasOne<Charge>().WithMany().HasForeignKey(l => l.ChargeId).OnDelete(DeleteBehavior.Restrict);
            line.HasIndex(l => l.ChargeId);
        });
        builder.Navigation(i => i.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
