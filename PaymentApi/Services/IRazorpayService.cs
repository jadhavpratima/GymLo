using PaymentApi.Models;

namespace PaymentApi.Services;

public interface IRazorpayService
{
    Task<GatewayPayment> CreateQrAsync(
        string keyId,
        string orderId,
        long amountPaise,
        CancellationToken cancellationToken);

    Task<string?> GetCapturedPaymentAsync(
        string qrCodeId,
        long expectedAmountPaise,
        CancellationToken cancellationToken);

    Task CloseQrAsync(string qrCodeId, CancellationToken cancellationToken);
}
