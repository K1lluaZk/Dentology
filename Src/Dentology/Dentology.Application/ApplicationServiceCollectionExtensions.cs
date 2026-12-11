using Dentology.Application.Auth;
using Dentology.Application.Branches;
using Dentology.Application.Clinics;
using Dentology.Application.Patients;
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
        services.AddScoped<IMedicalRecordService, MedicalRecordService>();
        services.AddScoped<IInsuranceProviderService, InsuranceProviderService>();
        return services;
    }
}
