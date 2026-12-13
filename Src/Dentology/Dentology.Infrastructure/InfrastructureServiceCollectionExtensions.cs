using Dentology.Domain.Billing;
using Dentology.Domain.Clinical;
using Dentology.Domain.Patients;
using Dentology.Domain.Repository;
using Dentology.Domain.Scheduling;
using Dentology.Domain.Treatment;
using Dentology.Infrastructure.Import;
using Dentology.Infrastructure.Pdf;
using Dentology.Infrastructure.Repositories;
using Dentology.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>Repositories, unit of work and security services. Call after <c>AddPersistence</c>.</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddScoped(typeof(IRepository<>), typeof(BaseRepository<>));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IClinicRepository, ClinicRepository>();
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IMedicalRecordRepository, MedicalRecordRepository>();
        services.AddScoped<ISchedulingRepository, SchedulingRepository>();
        services.AddScoped<IClinicalRepository, ClinicalRepository>();
        services.AddScoped<IOdontogramRepository, OdontogramRepository>();
        services.AddScoped<ITreatmentPlanRepository, TreatmentPlanRepository>();
        services.AddScoped<IBillingRepository, BillingRepository>();
        services.AddScoped<IFiscalRepository, FiscalRepository>();
        services.AddSingleton<IReceiptRenderer, ReceiptRenderer>();
        services.AddSingleton<IInvoiceRenderer, InvoiceRenderer>();
        services.AddSingleton<ICashClosingRenderer, CashClosingRenderer>();
        services.AddSingleton<IOdontogramRenderer, OdontogramRenderer>();
        services.AddSingleton<IQuoteRenderer, QuoteRenderer>();
        services.AddSingleton<ITabularFileReader, TabularFileReader>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        return services;
    }
}
