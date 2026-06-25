using System.ClientModel;
using System.ClientModel.Primitives;
using CagDemo.Infrastructure.Resilience;
using NSubstitute;
using Xunit;

namespace CagDemo.Tests.Infrastructure.Resilience;

public class HttpErrorClassifierTests
{
    private readonly HttpErrorClassifier _classifier = new();

    private static ClientResultException WithStatus(int status)
    {
        var response = Substitute.For<PipelineResponse>();
        response.Status.Returns(status);
        return new ClientResultException("upstream error", response);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public void AuthStatus_ViaClientResultException_FailsFast(int status)
    {
        Assert.Equal(ErrorStrategy.FailFast, _classifier.Classify(WithStatus(status)));
    }

    [Fact]
    public void RateLimitStatus_ViaClientResultException_RetriesWithDelay()
    {
        Assert.Equal(ErrorStrategy.RetryDelay, _classifier.Classify(WithStatus(429)));
    }

    [Theory]
    [InlineData(408)]
    [InlineData(504)]
    public void TimeoutStatus_ViaClientResultException_RetriesSame(int status)
    {
        Assert.Equal(ErrorStrategy.RetrySame, _classifier.Classify(WithStatus(status)));
    }

    [Fact]
    public void Status_ViaInnerException_IsAlsoClassified()
    {
        var wrapped = new InvalidOperationException("wrapper", WithStatus(429));
        Assert.Equal(ErrorStrategy.RetryDelay, _classifier.Classify(wrapped));
    }

    [Theory]
    [InlineData("rate limit reached")]
    [InlineData("quota exceeded for this key")]
    [InlineData("HTTP 429 from provider")]
    public void Message_RateLimitWording_RetriesWithDelay(string message)
    {
        Assert.Equal(ErrorStrategy.RetryDelay, _classifier.Classify(new Exception(message)));
    }

    [Theory]
    [InlineData("unauthorized access")]
    [InlineData("forbidden: invalid api key")]
    public void Message_AuthWording_FailsFast(string message)
    {
        Assert.Equal(ErrorStrategy.FailFast, _classifier.Classify(new Exception(message)));
    }

    [Theory]
    [InlineData("request timeout")]
    [InlineData("the operation timed out")]
    public void Message_TimeoutWording_RetriesSame(string message)
    {
        Assert.Equal(ErrorStrategy.RetrySame, _classifier.Classify(new Exception(message)));
    }

    [Fact]
    public void UnrecognizedError_FallsOver()
    {
        Assert.Equal(ErrorStrategy.Failover, _classifier.Classify(new Exception("something unexpected")));
    }
}
