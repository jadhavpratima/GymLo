using System.ComponentModel.DataAnnotations;

namespace PaymentApi.Contracts;

public enum PaymentProvider
{
    PhonePe,
    Razorpay
}

/// <summary>Starts a fixed-amount UPI QR payment for one kiosk order.</summary>
public sealed record CreatePaymentRequest
{
    /// <summary>The payment gateway configured by the administrator.</summary>
    [Required]
    public required PaymentProvider Provider { get; init; }

    /// <summary>PhonePe MID or Razorpay Key ID; never a secret key.</summary>
    [Required, StringLength(100)]
    public required string AccountId { get; init; }

    /// <summary>Optional Razorpay Key Secret configured for this kiosk. Not exposed in responses.</summary>
    [StringLength(500)]
    public string? AccountSecret { get; init; }

    /// <summary>The kiosk's unique order reference.</summary>
    [Required, StringLength(100)]
    public required string OrderId { get; init; }
    /// <summary>The exact order total in rupees.</summary>
    [Range(typeof(decimal), "0.01", "999999.99")]
    public required decimal Amount { get; init; }
}

/// <summary>Returns the generated QR and the server-side payment session ID.</summary>
public sealed record CreatePaymentResponse(
    string PaymentId,
    PaymentProvider Provider,
    string QrPayload,
    string? QrImageBase64,
    DateTimeOffset ExpiresAt);

/// <summary>Returns the verified state of a payment session.</summary>
public sealed record PaymentStatusResponse(
    string PaymentId,
    PaymentProvider Provider,
    string Status,
    string? ProviderReference,
    DateTimeOffset ExpiresAt);
