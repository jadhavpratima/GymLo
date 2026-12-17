using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using PaymentApi.Contracts;
using PaymentApi.Services;

namespace PaymentApi.Endpoints;

public static class PaymentEndpoints
{
    public static WebApplication MapPaymentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/payments/qr", async Task<Results<Created<CreatePaymentResponse>, BadRequest<ProblemDetails>>> (
            CreatePaymentRequest request,
            IPaymentService paymentService,
            CancellationToken cancellationToken) =>
        {
            if (!Enum.IsDefined(request.Provider) ||
                string.IsNullOrWhiteSpace(request.AccountId) ||
                string.IsNullOrWhiteSpace(request.OrderId) ||
                request.Amount <= 0 ||
                request.Amount > 999999.99m)
            {
                return TypedResults.BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid payment request",
                    Detail = "Provider, account ID, order ID, and a positive amount are required."
                });
            }

            CreatePaymentResponse response =
                await paymentService.CreateAsync(request, cancellationToken);

            return TypedResults.Created(
                $"/api/payments/{response.PaymentId}",
                response);
        })
        .WithName("CreatePaymentQr")
        .WithSummary("Create a single-use UPI QR for an order")
        .WithDescription("Creates a QR through the selected PhonePe or Razorpay account.")
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status502BadGateway)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        app.MapGet("/api/payments/{paymentId}", async Task<Results<Ok<PaymentStatusResponse>, NotFound<ProblemDetails>>> (
            string paymentId,
            IPaymentService paymentService,
            CancellationToken cancellationToken) =>
        {
            PaymentStatusResponse? response =
                await paymentService.GetStatusAsync(paymentId, cancellationToken);

            return response is null
                ? TypedResults.NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Payment not found",
                    Detail = "The payment session does not exist."
                })
                : TypedResults.Ok(response);
        })
        .WithName("GetPaymentStatus")
        .WithSummary("Get server-verified payment status")
        .WithDescription("Returns paid only after the selected gateway confirms the exact amount.")
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status502BadGateway);

        app.MapPost("/api/payments/{paymentId}/cancel", async Task<Results<NoContent, NotFound<ProblemDetails>>> (
            string paymentId,
            IPaymentService paymentService,
            CancellationToken cancellationToken) =>
        {
            if (await paymentService.CancelAsync(paymentId, cancellationToken) is null)
            {
                return TypedResults.NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Payment not found",
                    Detail = "The payment session does not exist."
                });
            }

            return TypedResults.NoContent();
        })
        .WithName("CancelPayment")
        .WithSummary("Cancel a pending payment session")
        .WithDescription("Closes an active Razorpay QR before returning to the kiosk home screen.")
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status502BadGateway);

        return app;
    }
}
