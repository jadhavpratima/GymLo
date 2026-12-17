using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using PaymentApi.Models;

namespace PaymentApi.Services;

public sealed class RazorpayService : IRazorpayService
{
    private const string ApiRoot = "https://api.razorpay.com/v1/payments/qr_codes";

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public RazorpayService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<GatewayPayment> CreateQrAsync(
        string keyId,
        string? keySecret,
        string orderId,
        long amountPaise,
        CancellationToken cancellationToken)
    {
        string secret = ResolveSecret(keyId, keySecret);
        long closeBy = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();

        var requestBody = new
        {
            type = "upi_qr",
            name = "GYMLO",
            usage = "single_use",
            fixed_amount = true,
            payment_amount = amountPaise,
            description = $"GYMLO order {orderId}",
            close_by = closeBy,
            notes = new Dictionary<string, string>
            {
                ["order_id"] = orderId
            }
        };

        using HttpRequestMessage request =
            CreateRequest(HttpMethod.Post, ApiRoot, keyId, secret);
        request.Content = JsonContent.Create(requestBody);

        using HttpResponseMessage response =
            await _httpClient.SendAsync(request, cancellationToken);

        using JsonDocument document =
            await ReadSuccessfulJsonAsync(response, cancellationToken);

        JsonElement root = document.RootElement;
        string qrCodeId = ReadString(root, "id");
        string imageUrl = ReadString(root, "image_url");

        if (string.IsNullOrWhiteSpace(qrCodeId) ||
            !Uri.TryCreate(imageUrl, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            (uri.Host != "rzp.io" && !uri.Host.EndsWith(".razorpay.com", StringComparison.OrdinalIgnoreCase)))
        {
            throw new PaymentProviderException(
                "Razorpay returned invalid QR data.");
        }

        using HttpResponseMessage imageResponse =
            await _httpClient.GetAsync(uri, cancellationToken);

        if (!imageResponse.IsSuccessStatusCode ||
            imageResponse.Content.Headers.ContentType?.MediaType?.StartsWith(
                "image/",
                StringComparison.OrdinalIgnoreCase) != true)
        {
            throw new PaymentProviderException(
                "Razorpay did not return a QR image.");
        }

        byte[] imageBytes =
            await imageResponse.Content.ReadAsByteArrayAsync(cancellationToken);

        if (imageBytes.Length == 0 || imageBytes.Length > 1_000_000)
        {
            throw new PaymentProviderException(
                "Razorpay returned an invalid QR image.");
        }

        return new GatewayPayment(
            qrCodeId,
            imageUrl,
            Convert.ToBase64String(imageBytes),
            DateTimeOffset.FromUnixTimeSeconds(closeBy));
    }

    public async Task<string?> GetCapturedPaymentAsync(
        string qrCodeId,
        long expectedAmountPaise,
        string keyId,
        string? keySecret,
        CancellationToken cancellationToken)
    {
        string secret = ResolveSecret(keyId, keySecret);
        string url = $"{ApiRoot}/{Uri.EscapeDataString(qrCodeId)}/payments?count=100";

        using HttpRequestMessage request =
            CreateRequest(HttpMethod.Get, url, keyId, secret);
        using HttpResponseMessage response =
            await _httpClient.SendAsync(request, cancellationToken);
        using JsonDocument document =
            await ReadSuccessfulJsonAsync(response, cancellationToken);

        if (!document.RootElement.TryGetProperty("items", out JsonElement items) ||
            items.ValueKind != JsonValueKind.Array)
        {
            throw new PaymentProviderException(
                "Razorpay returned an invalid payment status.");
        }

        foreach (JsonElement payment in items.EnumerateArray())
        {
            if (ReadString(payment, "status") != "captured" ||
                ReadString(payment, "currency") != "INR" ||
                !payment.TryGetProperty("amount", out JsonElement amount) ||
                !amount.TryGetInt64(out long paidAmount) ||
                paidAmount != expectedAmountPaise)
            {
                continue;
            }

            return ReadString(payment, "id");
        }

        return null;
    }

    public async Task CloseQrAsync(
        string qrCodeId,
        string keyId,
        string? keySecret,
        CancellationToken cancellationToken)
    {
        string secret = ResolveSecret(keyId, keySecret);
        string url = $"{ApiRoot}/{Uri.EscapeDataString(qrCodeId)}/close";

        using HttpRequestMessage request =
            CreateRequest(HttpMethod.Post, url, keyId, secret);
        using HttpResponseMessage response =
            await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new PaymentProviderException(
                "Razorpay could not close the payment QR.");
        }
    }

    private string ResolveSecret(string requestedKeyId, string? requestedKeySecret)
    {
        string keyId = requestedKeyId.Trim();
        string keySecret = requestedKeySecret?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(keyId))
        {
            throw new PaymentConfigurationException(
                "Razorpay Key ID is not configured.");
        }

        if (string.IsNullOrWhiteSpace(keySecret))
        {
            string configuredKeyId =
                _configuration["Razorpay:KeyId"]?.Trim() ?? "";
            keySecret =
                _configuration["Razorpay:KeySecret"]?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(configuredKeyId) ||
                string.IsNullOrWhiteSpace(keySecret))
            {
                throw new PaymentConfigurationException(
                    "Razorpay credentials are not configured on the Pi.");
            }

            if (!string.Equals(keyId, configuredKeyId, StringComparison.Ordinal))
            {
                throw new PaymentConfigurationException(
                    "The Razorpay Key ID does not match the key configured on the Pi.");
            }
        }

        return keySecret;
    }

    private static HttpRequestMessage CreateRequest(
        HttpMethod method,
        string url,
        string keyId,
        string secret)
    {
        var request = new HttpRequestMessage(method, url);
        string credentials = Convert.ToBase64String(
            Encoding.UTF8.GetBytes($"{keyId}:{secret}"));
        request.Headers.Authorization =
            new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private static async Task<JsonDocument> ReadSuccessfulJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new PaymentProviderException(
                "Razorpay request failed. Check gateway configuration and try again.");
        }

        try
        {
            return await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new PaymentProviderException(
                "Razorpay returned an invalid response.");
        }
    }

    private static string ReadString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out JsonElement value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
    }
}
