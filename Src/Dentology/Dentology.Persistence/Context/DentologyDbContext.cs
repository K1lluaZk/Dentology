using System.Linq.Expressions;
using Dentology.Domain.Auditing;
using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Core;
using Dentology.Domain.Identity;
using Dentology.Domain.Patients;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Dentology.Persistence.Conventions;
using Microsoft.EntityFrameworkCore;

namespace Dentology.Persistence.Context;

/// <summary>
/// EF Core context for the whole application (SQLite for now, see docs/decisions.md D5).
/// Entity configurations live in <c>Configurations/</c> as <c>IEntityTypeConfiguration</c> classes.
/// </summary>
public class DentologyDbContext : DbContext
{
    /// <summary>Name of the global query filter that hides soft-deleted rows.</summary>
    public const string SoftDeleteFilter = "SoftDelete";

    /// <summary>Name of the global query filter that hides other clinics' rows.</summary>
    public const string TenantFilter = "Tenant";

    private readonly ICurrentUserContext _currentUser;

    public DentologyDbContext(DbContextOptions<DentologyDbContext> options, ICurrentUserContext currentUser)
        : base(options)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
    }

    /// <summary>For derived contexts (tests) that need their own options type.</summary>
    protected DentologyDbContext(DbContextOptions options, ICurrentUserContext currentUser)
        : base(options)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
    }

    /// <summary>
    /// Tenant used by the query filter, read on every query (EF parameterizes context members).
    /// </summary>
    public Guid? CurrentClinicId => _currentUser.ClinicId;

    public DbSet<Clinic> Clinics => Set<Clinic>();

    public DbSet<Branch> Branches => Set<Branch>();

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<Patient> Patients => Set<Patient>();

    public DbSet<PatientInsurance> PatientInsurances => Set<PatientInsurance>();

    public DbSet<InsuranceProvider> InsuranceProviders => Set<InsuranceProvider>();

    public DbSet<MedicalHistory> MedicalHistories => Set<MedicalHistory>();

    public DbSet<MedicalAlert> MedicalAlerts => Set<MedicalAlert>();

    public DbSet<Chair> Chairs => Set<Chair>();

    public DbSet<DentistSchedule> DentistSchedules => Set<DentistSchedule>();

    public DbSet<BlockedSlot> BlockedSlots => Set<BlockedSlot>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<AppointmentStatusHistory> AppointmentStatusHistory => Set<AppointmentStatusHistory>();

    public DbSet<Procedure> Procedures => Set<Procedure>();

    public DbSet<ClinicalNote> ClinicalNotes => Set<ClinicalNote>();

    public DbSet<ClinicalNoteAddendum> ClinicalNoteAddenda => Set<ClinicalNoteAddendum>();

    public DbSet<OdontogramVersion> OdontogramVersions => Set<OdontogramVersion>();

    public DbSet<TreatmentPlan> TreatmentPlans => Set<TreatmentPlan>();

    public DbSet<Charge> Charges => Set<Charge>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();

    public DbSet<FiscalSequence> FiscalSequences => Set<FiscalSequence>();

    public DbSet<Invoice> Invoices => Set<Invoice>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // SQLite does not keep DateTime.Kind; every date in the database is UTC.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DentologyDbContext).Assembly);
        ApplyGlobalFilters(modelBuilder);
    }

    /// <summary>
    /// Two named filters on every <see cref="BaseEntity"/> type:
    /// <see cref="SoftDeleteFilter"/> hides deleted rows and <see cref="TenantFilter"/> hides rows of
    /// other clinics (no tenant = no rows). Ignore one by name with <c>IgnoreQueryFilters([...])</c>.
    /// </summary>
    private void ApplyGlobalFilters(ModelBuilder modelBuilder)
    {
        var rootEntityTypes = modelBuilder.Model.GetEntityTypes()
            .Where(type => typeof(BaseEntity).IsAssignableFrom(type.ClrType) && type.BaseType is null)
            .ToList();

        var currentClinicId = Expression.Property(Expression.Constant(this), nameof(CurrentClinicId));

        foreach (var entityType in rootEntityTypes)
        {
            var entity = Expression.Parameter(entityType.ClrType, "entity");

            var isNotDeleted = Expression.Lambda(
                Expression.Not(Expression.Property(entity, nameof(BaseEntity.IsDeleted))),
                entity);

            var belongsToCurrentClinic = Expression.Lambda(
                Expression.Equal(
                    Expression.Convert(Expression.Property(entity, nameof(BaseEntity.ClinicId)), typeof(Guid?)),
                    currentClinicId),
                entity);

            // Ids are created in code (Guid.NewGuid). Telling EF so makes it insert, not update,
            // a new child added to a loaded entity's collection.
            modelBuilder.Entity(entityType.ClrType).Property(nameof(BaseEntity.Id)).ValueGeneratedNever();

            modelBuilder.Entity(entityType.ClrType)
                .HasQueryFilter(SoftDeleteFilter, isNotDeleted)
                .HasQueryFilter(TenantFilter, belongsToCurrentClinic);
        }
    }
}
