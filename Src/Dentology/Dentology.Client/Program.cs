using System.Globalization;
using Dentology.Client;
using Dentology.Client.Features.Admin;
using Dentology.Client.Features.Billing;
using Dentology.Client.Features.Clinical;
using Dentology.Client.Features.Patients;
using Dentology.Client.Features.Schedule;
using Dentology.Client.Features.TreatmentPlans;
using Dentology.Client.Shared.Auth;
using Dentology.Contracts.Dtos.Scheduling;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The UI is Spanish only (Dominican Republic). Text lives in Resources/*.resx.
CultureInfo.DefaultThreadCurrentCulture = LocalizationSetup.UiCulture;
CultureInfo.DefaultThreadCurrentUICulture = LocalizationSetup.UiCulture;
builder.Services.AddClientLocalization();

// Typed API clients are added per feature; they all point at the API base URL.
var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? builder.HostEnvironment.BaseAddress;
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(apiBaseUrl) });

builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IAuthApi, AuthApiClient>();
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
builder.Services.AddScoped<ISessionService>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());

builder.Services.AddScoped<IPatientsApi, PatientsApi>();
builder.Services.AddScoped<IPatientImportApi, PatientImportApi>();
builder.Services.AddScoped<IMedicalRecordsApi, MedicalRecordsApi>();
builder.Services.AddScoped<ISchedulingApi, SchedulingApi>();
builder.Services.AddScoped<IClinicalApi, ClinicalApi>();
builder.Services.AddScoped<IOdontogramApi, OdontogramApi>();
builder.Services.AddScoped<ITreatmentPlansApi, TreatmentPlansApi>();
builder.Services.AddScoped<IBillingApi, BillingApi>();
builder.Services.AddScoped<IFiscalSettingsApi, FiscalSettingsApi>();
builder.Services.AddScoped<IUsersApi, UsersApi>();
builder.Services.AddScoped<IScheduleLiveUpdates>(sp => new ScheduleLiveUpdates(
    sp.GetRequiredService<ISessionService>(),
    new Uri(new Uri(apiBaseUrl), ScheduleHubContract.Path.TrimStart('/'))));

await builder.Build().RunAsync();
