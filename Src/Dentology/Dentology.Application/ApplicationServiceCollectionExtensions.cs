using Dentology.Application.Auth;
using Dentology.Application.Billing;
using Dentology.Application.Branches;
using Dentology.Application.Clinical;
using Dentology.Application.Clinics;
using Dentology.Application.Patients;
using Dentology.Application.Scheduling;
using Dentology.Application.Treatment;
using Dentology.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace Dentology.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IBranchService, BranchService>();
        services.AddScoped<IClinicService, ClinicService>();
        services.AddScoped<IPatientService, PatientService>();
        services.AddScoped<IPatientImportService, PatientImportService>();
        services.AddScoped<IMedicalRecordService, MedicalRecordService>();
        services.AddScoped<IInsuranceProviderService, InsuranceProviderService>();
        services.AddScoped<ISchedulingLookup, SchedulingLookup>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<IAppointmentLifecycleService, AppointmentLifecycleService>();
        services.AddScoped<IAgendaService, AgendaService>();
        services.AddScoped<IScheduleSetupService, ScheduleSetupService>();
        services.AddScoped<IProcedureCatalogService, ProcedureCatalogService>();
        services.AddScoped<IClinicalNoteService, ClinicalNoteService>();
        services.AddScoped<IOdontogramService, OdontogramService>();
        services.AddScoped<ITreatmentPlanService, TreatmentPlanService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IInvoiceIssuer, InvoiceIssuer>();
        services.AddScoped<IFiscalService, FiscalService>();
        services.AddScoped<ICashRegisterService, CashRegisterService>();
        return services;
    }
}
