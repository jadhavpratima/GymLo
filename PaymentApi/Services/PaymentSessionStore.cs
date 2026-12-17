using System.Text.Json;
using PaymentApi.Models;

namespace PaymentApi.Services;

public sealed class PaymentSessionStore
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _filePath;
    private readonly Dictionary<string, PaymentSession> _sessions;

    public PaymentSessionStore(IConfiguration configuration)
    {
        _filePath =
            configuration["PaymentStore:FilePath"] ??
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Gymlo",
                "payment-sessions.json");

        string? directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _sessions = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<Dictionary<string, PaymentSession>>(
                  File.ReadAllText(_filePath),
                  JsonOptions) ?? new Dictionary<string, PaymentSession>()
            : new Dictionary<string, PaymentSession>();
    }

    public async Task AddAsync(
        PaymentSession session,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _sessions[session.PaymentId] = session;
            await SaveAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PaymentSession?> GetAsync(
        string paymentId,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _sessions.TryGetValue(paymentId, out PaymentSession? session)
                ? session
                : null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task UpdateAsync(
        PaymentSession session,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _sessions[session.PaymentId] = session;
            await SaveAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        string temporaryPath = _filePath + ".tmp";
        string json = JsonSerializer.Serialize(_sessions, JsonOptions);
        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
        File.Move(temporaryPath, _filePath, overwrite: true);
    }
}
