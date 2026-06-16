namespace CagDemo.Infrastructure.Resilience;

public sealed class ServiceDegradedException : Exception
{
    public ServiceDegradedException(string message) : base(message) { }
}
