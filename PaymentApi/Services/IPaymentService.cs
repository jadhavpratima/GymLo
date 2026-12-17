using PaymentApi.Contracts;

namespace PaymentApi.Services;

public interface IPaymentService
{
    Task<CreatePaymentResponse> CreateAsync(
        CreatePaymentRequest request,
        CancellationToken cancellationToken);

    Task<PaymentStatusResponse?> GetStatusAsync(
        string paymentId,
        CancellationToken cancellationToken);

    Task<PaymentStatusResponse?> CancelAsync(
        string paymentId,
        CancellationToken cancellationToken);
}
