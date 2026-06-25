using CagDemo.Infrastructure.Resilience;
using Xunit;

namespace CagDemo.Tests.Infrastructure.Resilience;

public class ExponentialBackoffStrategyTests
{
    // The strategy applies ±20% jitter, so an exact value is not assertable.
    // The contract is: delay grows exponentially (base = initial * 2^(attempt-1))
    // and the returned value always lands within the [-20%, +20%] jitter band.
    private const int InitialDelayMs = 1000;

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(2, 2000)]
    [InlineData(3, 4000)]
    public void ComputeDelay_GrowsExponentially_WithinJitterBand(int attempt, double expectedBaseMs)
    {
        var strategy = new ExponentialBackoffStrategy(InitialDelayMs);

        double lower = expectedBaseMs * 0.8;
        double upper = expectedBaseMs * 1.2;

        // Sample repeatedly: every sample must stay inside the jitter band.
        for (int i = 0; i < 200; i++)
        {
            double actual = strategy.ComputeDelay(attempt).TotalMilliseconds;
            Assert.InRange(actual, lower, upper);
        }
    }

    [Fact]
    public void ComputeDelay_LaterAttempt_HasStrictlyLargerBand_ThanEarlier()
    {
        var strategy = new ExponentialBackoffStrategy(InitialDelayMs);

        // The max of attempt N (1.2 * base) is below the min of attempt N+1 (0.8 * 2*base),
        // because 1.2 < 1.6 — so bands never overlap and growth is unambiguous.
        double attempt1Max = strategy.ComputeDelay(1).TotalMilliseconds; // <= 1200
        double attempt2Min = strategy.ComputeDelay(2).TotalMilliseconds; // >= 1600

        Assert.True(attempt1Max <= 1200);
        Assert.True(attempt2Min >= 1600);
    }
}
