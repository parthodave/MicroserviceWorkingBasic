using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Microservices.Shared;

public sealed class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger,
    IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogDebug("Request was cancelled by the caller. TraceId: {TraceId}", traceId);
            return true;
        }

        if (httpContext.Response.HasStarted)
        {
            logger.LogError(exception, "Cannot write an error response after the response has started. TraceId: {TraceId}", traceId);
            return false;
        }

        var apiException = exception as ServiceApiException;
        var statusCode = apiException?.StatusCode ?? StatusCodes.Status500InternalServerError;
        var title = apiException?.Title ?? "An unexpected error occurred.";
        var detail = apiException?.Detail ?? "The server could not complete the request.";
        var endpointName = httpContext.GetEndpoint()?.DisplayName ?? "Unknown endpoint";

        if (apiException is null)
        {
            logger.LogError(
                exception,
                "Unhandled exception for {Method} {EndpointName}. TraceId: {TraceId}",
                httpContext.Request.Method,
                endpointName,
                traceId);
        }
        else
        {
            logger.LogWarning(
                exception,
                "Request failed with {ErrorCode} for {Method} {EndpointName}. TraceId: {TraceId}",
                apiException.Code,
                httpContext.Request.Method,
                endpointName,
                traceId);
        }

        var problemDetails = new ProblemDetails
        {
            Type = "about:blank",
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = $"urn:request:{traceId}"
        };
        problemDetails.Extensions["traceId"] = traceId;
        if (apiException is not null)
        {
            problemDetails.Extensions["code"] = apiException.Code;
        }

        httpContext.Response.StatusCode = statusCode;
        if (!await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problemDetails
            }))
        {
            httpContext.Response.ContentType = "application/problem+json";
            await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        }

        return true;
    }
}
