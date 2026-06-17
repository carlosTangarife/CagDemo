namespace CagDemo.Infrastructure.Resilience;

public enum ErrorStrategy
{
    Failover,    // transient error — skip provider, try next
    RetryDelay,  // rate limit — retry same provider with exponential backoff
    RetrySame,   // timeout — retry same provider with minimal delay
    FailFast     // auth error — skip provider immediately, no point retrying
}
