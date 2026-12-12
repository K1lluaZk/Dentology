using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dentology.Persistence.Configurations;

internal sealed class ChairConfiguration : IEntityTypeConfiguration<Chair>
{
    public void Configure(EntityTypeBuilder<Chair> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(Chair.NameMaxLength).IsRequired();
        builder.HasOne<Branch>().WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.BranchId, c.Name }).IsUnique();
    }
}

internal sealed class DentistScheduleConfiguration : IEntityTypeConfiguration<DentistSchedule>
{
    public void Configure(EntityTypeBuilder<DentistSchedule> builder)
    {
        builder.Property(s => s.DayOfWeek).HasConversion<string>().HasMaxLength(16);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.DentistId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(s => s.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.ClinicId, s.DentistId });
    }
}

internal sealed class BlockedSlotConfiguration : IEntityTypeConfiguration<BlockedSlot>
{
    public void Configure(EntityTypeBuilder<BlockedSlot> builder)
    {
        builder.Property(b => b.Reason).HasMaxLength(BlockedSlot.ReasonMaxLength).IsRequired();
        builder.Ignore(b => b.IsWholeBranch);
        builder.HasOne<Branch>().WithMany().HasForeignKey(b => b.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Chair>().WithMany().HasForeignKey(b => b.ChairId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(b => b.DentistId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => new { b.BranchId, b.StartsAt });
    }
}

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.Property(a => a.Reason).HasMaxLength(Appointment.ReasonMaxLength);
        builder.Property(a => a.CancellationReason).HasMaxLength(Appointment.CancellationReasonMaxLength);
        builder.Property(a => a.NoShowReason).HasMaxLength(Appointment.CancellationReasonMaxLength);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(24);
        builder.Ignore(a => a.Range);
        builder.HasOne<Patient>().WithMany().HasForeignKey(a => a.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.DentistId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Chair>().WithMany().HasForeignKey(a => a.ChairId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.ClinicId, a.Number }).IsUnique();
        builder.HasIndex(a => new { a.BranchId, a.StartsAt });
        builder.HasIndex(a => new { a.DentistId, a.StartsAt });
        builder.HasIndex(a => new { a.PatientId, a.StartsAt });
    }
}

internal sealed class AppointmentStatusHistoryConfiguration : IEntityTypeConfiguration<AppointmentStatusHistory>
{
    public void Configure(EntityTypeBuilder<AppointmentStatusHistory> builder)
    {
        builder.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(24);
        builder.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(24);
        builder.Property(h => h.Comment).HasMaxLength(AppointmentStatusHistory.CommentMaxLength);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(h => h.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(h => new { h.AppointmentId, h.ChangedAt });
    }
}
