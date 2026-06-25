namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// Input guardrail (Layer 2). Invoked before the prompt is composed and before the cache is
/// consulted, so an unsafe input never gets a fast cached answer. Throws
/// <see cref="InputModerationException"/> when a check trips in enforcing mode.
/// </summary>
public interface IInputModerator
{
    Task ValidateAsync(string description, CancellationToken cancellationToken = default);
}
