using CagDemo.Framework;

namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// Thrown when an input guardrail trips in enforcing mode. Carries the stable <see cref="Code"/>
/// (one of the moderation values in <see cref="ApiErrorCodes"/>) so the endpoint maps it to a
/// <c>400</c> with the right discriminator. Fail policy: exception.
/// </summary>
public sealed class InputModerationException : Exception
{
    public string Code { get; }

    public InputModerationException(string code, string message) : base(message)
    {
        Code = code;
    }
}
