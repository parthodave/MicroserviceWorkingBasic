using Microsoft.AspNetCore.Http;

namespace Microservices.Shared;

public sealed class ServiceApiException : Exception
{
    public ServiceApiException(int statusCode, string code, string title, string detail, Exception? innerException = null)
        : base(detail, innerException)
    {
        if (statusCode is < 400 or > 599)
        {
            throw new ArgumentOutOfRangeException(nameof(statusCode), "API exception status codes must be between 400 and 599.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);

        StatusCode = statusCode;
        Code = code;
        Title = title;
        Detail = detail;
    }

    public int StatusCode { get; }
    public string Code { get; }
    public string Title { get; }
    public string Detail { get; }

    public static ServiceApiException DependencyUnavailable(Exception innerException) =>
        new(
            StatusCodes.Status502BadGateway,
            "DEPENDENCY_UNAVAILABLE",
            "A required service could not be reached.",
            "The request could not be completed because a required service is unavailable.",
            innerException);

    public static ServiceApiException DependencyCircuitOpen(Exception innerException) =>
        new(
            StatusCodes.Status503ServiceUnavailable,
            "DEPENDENCY_CIRCUIT_OPEN",
            "A required service is temporarily unavailable.",
            "Retry the request later.",
            innerException);

    public static ServiceApiException DependencyTimedOut(Exception innerException) =>
        new(
            StatusCodes.Status504GatewayTimeout,
            "DEPENDENCY_TIMEOUT",
            "A required service timed out.",
            "A required service did not respond within the allotted time.",
            innerException);
}
