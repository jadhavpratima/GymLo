using PaymentApi.Models;

namespace PaymentApi.Services;

public interface IRazorpayService
{
    Task<GatewayPayment> CreateQrAsync(
        string keyId,
        string? keySecret,
        string orderId,
        long amountPaise,
        CancellationToken cancellationToken);

    Task<string?> GetCapturedPaymentAsync(
        string qrCodeId,
        long expectedAmountPaise,
        string keyId,
        string? keySecret,
        CancellationToken cancellationToken);

    Task CloseQrAsync(
        string qrCodeId,
        string keyId,
        string? keySecret,
        CancellationToken cancellationToken);
}
