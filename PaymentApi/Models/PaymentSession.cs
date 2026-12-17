using PaymentApi.Contracts;

namespace PaymentApi.Models;

public sealed record PaymentSession(
    string PaymentId,
    PaymentProvider Provider,
    string AccountId,
    string? AccountSecret,
    string OrderId,
    long AmountPaise,
    string ProviderReference,
    string QrPayload,
    string? QrImageBase64,
    DateTimeOffset ExpiresAt,
    string Status,
    string? ConfirmedPaymentReference);

public sealed record GatewayPayment(
    string ProviderReference,
    string QrPayload,
    string? QrImageBase64,
    DateTimeOffset ExpiresAt);
