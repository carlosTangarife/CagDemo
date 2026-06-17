namespace CagDemo.Infrastructure.Resilience;

public interface IBackoffStrategy
{
    TimeSpan ComputeDelay(int attempt);
}
