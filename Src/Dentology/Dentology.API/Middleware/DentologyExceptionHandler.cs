using Dentology.Infrastructure.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Dentology.API.Middleware;

/// <summary>
/// Turns expected errors (<see cref="DentologyException"/>) into ProblemDetails with their status
/// and a <c>code</c> field. Other exceptions fall through to the default 500 handler.
/// </summary>
public sealed partial class DentologyExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<DentologyExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        if (exception is not DentologyException error)
        {
            return false;
        }

        LogHandled(logger, error.Code, error.StatusCode, error.Message);

        var problem = new ProblemDetails
        {
            Status = error.StatusCode,
            Title = error.Message,
        };
        problem.Extensions["code"] = error.Code;
        foreach (var (key, value) in error.Extensions)
        {
            problem.Extensions[key] = value;
        }

        httpContext.Response.StatusCode = error.StatusCode;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        }).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Request failed with {Code} ({StatusCode}): {Detail}")]
    private static partial void LogHandled(ILogger logger, string code, int statusCode, string detail);
}
