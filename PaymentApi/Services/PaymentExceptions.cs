namespace PaymentApi.Services;

public sealed class PaymentConfigurationException(string message)
    : Exception(message);

public sealed class PaymentProviderException(string message)
    : Exception(message);
