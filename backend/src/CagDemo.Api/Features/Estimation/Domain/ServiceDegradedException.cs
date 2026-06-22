namespace CagDemo.Features.Estimation.Domain;

public sealed class ServiceDegradedException : Exception
{
    public ServiceDegradedException(string message) : base(message) { }

    public ServiceDegradedException(string message, Exception innerException)
        : base(message, innerException) { }
}
