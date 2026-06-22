namespace CagDemo.Infrastructure.Resilience;

public class ExponentialBackoffStrategy : IBackoffStrategy
{
    private readonly int _initialDelayMs;

    public ExponentialBackoffStrategy(int initialDelayMs)
    {
        _initialDelayMs = initialDelayMs;
    }

    public TimeSpan ComputeDelay(int attempt)
    {
        double baseMs = _initialDelayMs * Math.Pow(2, attempt - 1);
        double jitter = Random.Shared.NextDouble() * 0.4 - 0.2;
        return TimeSpan.FromMilliseconds(baseMs * (1 + jitter));
    }
}
