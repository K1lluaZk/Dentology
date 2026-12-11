namespace Dentology.API.Middleware;

/// <summary>
/// Global error handling: expected errors become ProblemDetails with their own status and code
/// (<see cref="DentologyExceptionHandler"/>); anything else is a logged 500 ProblemDetails.
/// </summary>
public static class ExceptionHandlingExtensions
{
    public static IServiceCollection AddGlobalErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<DentologyExceptionHandler>();
        return services;
    }

    public static WebApplication UseGlobalErrorHandling(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        return app;
    }
}
