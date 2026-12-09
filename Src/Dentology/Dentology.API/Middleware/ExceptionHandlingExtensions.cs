namespace Dentology.API.Middleware;

/// <summary>
/// Global error handling: unhandled exceptions become RFC 7807 ProblemDetails responses
/// and are logged, instead of being swallowed.
/// </summary>
public static class ExceptionHandlingExtensions
{
    public static IServiceCollection AddGlobalErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails();
        return services;
    }

    public static WebApplication UseGlobalErrorHandling(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        return app;
    }
}
