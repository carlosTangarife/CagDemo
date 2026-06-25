namespace CagDemo.Infrastructure.Moderation;

/// <summary>
/// Abstraction over an external content-moderation API (e.g. OpenAI Moderation). Kept separate
/// from <see cref="IInputModerator"/> so the deterministic local heuristics stay unit-testable
/// without network access, and so the API call is decoupled from whichever provider serves the
/// estimate. Optional: when no implementation is registered the moderator runs heuristics only.
/// </summary>
public interface IContentModerationClient
{
    /// <summary>Returns true when the text is flagged by the moderation provider.</summary>
    Task<bool> IsFlaggedAsync(string text, CancellationToken cancellationToken = default);
}
