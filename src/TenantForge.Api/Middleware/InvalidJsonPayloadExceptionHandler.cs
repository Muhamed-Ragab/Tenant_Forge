using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace TenantForge.Api.Middleware;

/// <summary>
/// Maps malformed JSON or missing/unsupported polymorphic type discriminator errors
/// during request body binding to HTTP 400 ProblemDetails instead of HTTP 500.
/// </summary>
public sealed class InvalidJsonPayloadExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var isJsonError = exception is JsonException
            || (exception is NotSupportedException && string.Equals(exception.Source, "System.Text.Json", StringComparison.Ordinal))
            || (exception is BadHttpRequestException badRequest && badRequest.InnerException is JsonException or NotSupportedException);

        if (!isJsonError)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid JSON request payload.",
                Detail = "Request body could not be parsed. Verify JSON syntax and polymorphic step 'type' discriminators."
            }
        }).ConfigureAwait(false);
    }
}
