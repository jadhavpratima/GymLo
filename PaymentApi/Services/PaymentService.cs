using GymLo.Services;
using PaymentApi.Contracts;
using PaymentApi.Models;

namespace PaymentApi.Services;

public sealed class PaymentService : IPaymentService
{
    private readonly PhonePeService _phonePeService;
    private readonly IRazorpayService _razorpayService;
    private readonly PaymentSessionStore _sessionStore;

    public PaymentService(
        PhonePeService phonePeService,
        IRazorpayService razorpayService,
        PaymentSessionStore sessionStore)
    {
        _phonePeService = phonePeService;
        _razorpayService = razorpayService;
        _sessionStore = sessionStore;
    }

    public async Task<CreatePaymentResponse> CreateAsync(
        CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Provider) ||
            string.IsNullOrWhiteSpace(request.AccountId) ||
            string.IsNullOrWhiteSpace(request.OrderId) ||
            request.Amount <= 0 ||
            request.Amount > 999999.99m)
        {
            throw new ArgumentException("Payment details are invalid.");
        }

        long amountPaise = decimal.ToInt64(
            decimal.Round(
                request.Amount * 100m,
                0,
                MidpointRounding.AwayFromZero));

        string paymentId = Guid.NewGuid().ToString("N");
        DateTimeOffset expiresAt;
        GatewayPayment gatewayPayment;

        switch (request.Provider)
        {
            case PaymentProvider.PhonePe:
            {
                PhonePeService.PhonePeResponse result =
                    await _phonePeService.CreatePaymentAsync(
                        request.AccountId.Trim(),
                        request.Amount,
                        request.OrderId.Trim(),
                        cancellationToken);

                if (!result.Success || string.IsNullOrWhiteSpace(result.QrString))
                {
                    throw new PaymentProviderException(
                        "PhonePe could not create the payment QR.");
                }

                expiresAt = DateTimeOffset.UtcNow.AddMinutes(3);
                gatewayPayment = new GatewayPayment(
                    result.TransactionId,
                    result.QrString,
                    null,
                    expiresAt);
                break;
            }

            case PaymentProvider.Razorpay:
                gatewayPayment = await _razorpayService.CreateQrAsync(
                    request.AccountId.Trim(),
                    request.AccountSecret,
                    request.OrderId.Trim(),
                    amountPaise,
                    cancellationToken);
                expiresAt = gatewayPayment.ExpiresAt;
                break;

            default:
                throw new ArgumentException("Payment provider is not supported.");
        }

        var session = new PaymentSession(
            paymentId,
            request.Provider,
            request.AccountId.Trim(),
            request.AccountSecret?.Trim(),
            request.OrderId.Trim(),
            amountPaise,
            gatewayPayment.ProviderReference,
            gatewayPayment.QrPayload,
            gatewayPayment.QrImageBase64,
            expiresAt,
            "Pending",
            null);

        await _sessionStore.AddAsync(session, cancellationToken);

        return new CreatePaymentResponse(
            session.PaymentId,
            session.Provider,
            session.QrPayload,
            session.QrImageBase64,
            session.ExpiresAt);
    }

    public async Task<PaymentStatusResponse?> GetStatusAsync(
        string paymentId,
        CancellationToken cancellationToken)
    {
        PaymentSession? session =
            await _sessionStore.GetAsync(paymentId, cancellationToken);

        if (session is null)
        {
            return null;
        }

        if (session.Status != "Pending")
        {
            return ToResponse(session);
        }

        string? confirmedReference;
        bool amountMismatch = false;
        bool paymentFailed = false;

        if (session.Provider == PaymentProvider.PhonePe)
        {
            PhonePeService.PhonePeResponse result =
                await _phonePeService.CheckPaymentStatusAsync(
                    session.AccountId,
                    session.ProviderReference,
                    cancellationToken);

            if (result.Code == "PAYMENT_SUCCESS" &&
                result.AmountPaise == session.AmountPaise)
            {
                confirmedReference = session.ProviderReference;
            }
            else if (result.Code == "PAYMENT_SUCCESS")
            {
                confirmedReference = null;
                amountMismatch = true;
            }
            else if (result.Status == "PAYMENT_FAILED")
            {
                confirmedReference = null;
                paymentFailed = true;
            }
            else
            {
                confirmedReference = null;
            }
        }
        else
        {
            confirmedReference =
                await _razorpayService.GetCapturedPaymentAsync(
                    session.ProviderReference,
                    session.AmountPaise,
                    session.AccountId,
                    session.AccountSecret,
                    cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(confirmedReference))
        {
            session = session with
            {
                Status = "Paid",
                ConfirmedPaymentReference = confirmedReference
            };
        }
        else if (amountMismatch || paymentFailed)
        {
            session = session with { Status = "Failed" };
        }
        else if (DateTimeOffset.UtcNow >= session.ExpiresAt)
        {
            if (session.Provider == PaymentProvider.Razorpay)
            {
                await _razorpayService.CloseQrAsync(
                    session.ProviderReference,
                    session.AccountId,
                    session.AccountSecret,
                    cancellationToken);
            }

            session = session with { Status = "Expired" };
        }

        await _sessionStore.UpdateAsync(session, cancellationToken);
        return ToResponse(session);
    }

    public async Task<PaymentStatusResponse?> CancelAsync(
        string paymentId,
        CancellationToken cancellationToken)
    {
        PaymentSession? session =
            await _sessionStore.GetAsync(paymentId, cancellationToken);

        if (session is null)
            return null;

        if (session.Status != "Pending")
            return ToResponse(session);

        if (session.Provider == PaymentProvider.PhonePe)
        {
            PhonePeService.PhonePeResponse result =
                await _phonePeService.CheckPaymentStatusAsync(
                    session.AccountId,
                    session.ProviderReference,
                    cancellationToken);

            if (result.Code == "PAYMENT_SUCCESS")
            {
                session = result.AmountPaise == session.AmountPaise
                    ? session with
                    {
                        Status = "Paid",
                        ConfirmedPaymentReference = session.ProviderReference
                    }
                    : session with { Status = "Failed" };

                await _sessionStore.UpdateAsync(session, cancellationToken);
                return ToResponse(session);
            }
        }
        else
        {
            string? confirmedReference =
                await _razorpayService.GetCapturedPaymentAsync(
                    session.ProviderReference,
                    session.AmountPaise,
                    session.AccountId,
                    session.AccountSecret,
                    cancellationToken);

            if (!string.IsNullOrWhiteSpace(confirmedReference))
            {
                session = session with
                {
                    Status = "Paid",
                    ConfirmedPaymentReference = confirmedReference
                };
                await _sessionStore.UpdateAsync(session, cancellationToken);
                return ToResponse(session);
            }
        }

        if (session.Provider == PaymentProvider.Razorpay)
        {
            await _razorpayService.CloseQrAsync(
                session.ProviderReference,
                session.AccountId,
                session.AccountSecret,
                cancellationToken);
        }

        session = session with { Status = "Cancelled" };
        await _sessionStore.UpdateAsync(session, cancellationToken);
        return ToResponse(session);
    }

    private static PaymentStatusResponse ToResponse(PaymentSession session)
    {
        return new PaymentStatusResponse(
            session.PaymentId,
            session.Provider,
            session.Status,
            session.ConfirmedPaymentReference,
            session.ExpiresAt);
    }
}
