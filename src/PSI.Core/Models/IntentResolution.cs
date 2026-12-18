using PSI.Core.Models;

namespace PSI.Core.Models;

/// <summary>How an intent resolver classified a natural-language request.</summary>
public enum IntentResolutionStatus { Proposal, ClarificationRequired, Unsupported }

/// <summary>
/// Untrusted resolver output. A Proposal is only a candidate; the task planner
/// must validate it against the curated task and discovered capability catalogs.
/// </summary>
public sealed record IntentResolution(
    IntentResolutionStatus Status,
    TaskProposal? Proposal,
    string[] ClarifyingQuestions);

/// <summary>
/// Replaceable natural-language interpretation boundary. Implementations may use
/// a model or another resolver, but must return structured candidates rather than
/// executable scripts or commands.
/// </summary>
public interface ITaskIntentResolver
{
    Task<IntentResolution> ResolveAsync(
        string userRequest,
        AdministrativeTaskCatalog taskCatalog,
        CancellationToken cancellationToken = default);
}
