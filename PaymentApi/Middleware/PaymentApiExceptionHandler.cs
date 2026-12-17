using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using PaymentApi.Services;

namespace PaymentApi.Middleware;

public sealed class PaymentApiExceptionHandler(
    ILogger<PaymentApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        (int status, string title, string detail) = exception switch
        {
            ArgumentException => (
                StatusCodes.Status400BadRequest,
                "Invalid payment request",
                "Check the payment details and try again."),
            PaymentConfigurationException => (
                StatusCodes.Status503ServiceUnavailable,
                "Payment gateway is not configured",
                exception.Message),
            PaymentProviderException => (
                StatusCodes.Status502BadGateway,
                "Payment gateway request failed",
                exception.Message),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Payment service error",
                "The payment service could not complete the request.")
        };

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Payment API request failed.");
        }
        else
        {
            logger.LogWarning(exception, "Payment API rejected a request.");
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        }, cancellationToken);
        return true;
    }
}
