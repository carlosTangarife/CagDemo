namespace CagDemo.Infrastructure.Resilience;

public interface IErrorClassifier
{
    ErrorStrategy Classify(Exception ex);
}
