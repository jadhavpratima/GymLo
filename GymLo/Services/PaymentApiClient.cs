using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace GymLo.Services;

public sealed class PaymentApiClient : IDisposable
{
    private readonly HttpClient _httpClient;

    public PaymentApiClient()
    {
        string baseUrl =
            Environment.GetEnvironmentVariable("GYMLO_PAYMENT_API_URL") ??
            "http://127.0.0.1:5001/";

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp &&
             baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException(
                "The payment API URL is invalid.");
        }

        _httpClient = new HttpClient
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public async Task<CreatePaymentApiResponse> CreatePaymentAsync(
        string provider,
        string accountId,
        string orderId,
        decimal amount,
        string? accountSecret = null,
        CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response =
            await _httpClient.PostAsJsonAsync(
                "api/payments/qr",
                new
                {
                    provider,
                    accountId,
                    orderId,
                    amount,
                    accountSecret
                },
                cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<CreatePaymentApiResponse>(
                   cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException(
                   "The payment service returned an empty QR response.");
    }

    public async Task<PaymentStatusApiResponse> GetStatusAsync(
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response =
            await _httpClient.GetAsync(
                $"api/payments/{Uri.EscapeDataString(paymentId)}",
                cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<PaymentStatusApiResponse>(
                   cancellationToken: cancellationToken)
               ?? throw new InvalidOperationException(
                   "The payment service returned an empty status response.");
    }

    public async Task<PaymentStatusApiResponse> CancelAsync(
        string paymentId,
        CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response =
            await _httpClient.PostAsync(
                $"api/payments/{Uri.EscapeDataString(paymentId)}/cancel",
                content: null,
                cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);
        return await GetStatusAsync(paymentId, cancellationToken);
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        string message = response.StatusCode switch
        {
            System.Net.HttpStatusCode.BadRequest =>
                "Payment details are invalid.",
            System.Net.HttpStatusCode.ServiceUnavailable =>
                "Payment gateway credentials are not configured on the Raspberry Pi.",
            System.Net.HttpStatusCode.BadGateway =>
                "The payment gateway could not complete the request.",
            System.Net.HttpStatusCode.NotFound =>
                "The payment session could not be found.",
            _ => "The payment service is unavailable."
        };

        await response.Content.CopyToAsync(
            Stream.Null,
            cancellationToken);

        throw new InvalidOperationException(message);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}

public sealed record CreatePaymentApiResponse(
    [property: JsonPropertyName("paymentId")] string PaymentId,
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("qrPayload")] string QrPayload,
    [property: JsonPropertyName("qrImageBase64")] string? QrImageBase64,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

public sealed record PaymentStatusApiResponse(
    [property: JsonPropertyName("paymentId")] string PaymentId,
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("providerReference")] string? ProviderReference,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);
