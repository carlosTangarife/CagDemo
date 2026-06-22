using System.ClientModel;

namespace CagDemo.Infrastructure.Resilience;

public class HttpErrorClassifier : IErrorClassifier
{
    public ErrorStrategy Classify(Exception ex)
    {
        int? status = ExtractStatus(ex);

        return status switch
        {
            401 or 403 => ErrorStrategy.FailFast,
            429        => ErrorStrategy.RetryDelay,
            408 or 504 => ErrorStrategy.RetrySame,
            _          => ClassifyByMessage(ex)
        };
    }

    private static ErrorStrategy ClassifyByMessage(Exception ex)
    {
        string msg = ex.Message;

        if (msg.Contains("rate limit", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("quota exceeded", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("429", StringComparison.Ordinal))
        {
            return ErrorStrategy.RetryDelay;
        }

        if (msg.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("forbidden", StringComparison.OrdinalIgnoreCase))
        {
            return ErrorStrategy.FailFast;
        }

        if (msg.Contains("timeout", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("timed out", StringComparison.OrdinalIgnoreCase))
        {
            return ErrorStrategy.RetrySame;
        }

        return ErrorStrategy.Failover;
    }

    private static int? ExtractStatus(Exception ex)
    {
        if (ex is ClientResultException cre) { return cre.Status; }
        if (ex.InnerException is ClientResultException inner) { return inner.Status; }
        return null;
    }
}
