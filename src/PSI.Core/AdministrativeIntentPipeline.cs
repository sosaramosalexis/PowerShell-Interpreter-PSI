using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Passes a natural-language request to an injected intent resolver, then treats
/// its output as untrusted and validates any proposed task through the normal
/// administrative task planner. This component never authorizes or executes.
/// </summary>
public sealed class AdministrativeIntentPipeline
{
    private readonly ITaskIntentResolver _resolver;

    public AdministrativeIntentPipeline(ITaskIntentResolver resolver) =>
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

    public async Task<TaskPlanResult> PlanAsync(
        string userRequest,
        AdministrativeTaskCatalog taskCatalog,
        CapabilityCatalog capabilityCatalog,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(taskCatalog);
        ArgumentNullException.ThrowIfNull(capabilityCatalog);

        if (string.IsNullOrWhiteSpace(userRequest))
            return Reject(string.Empty, "IntentRequestRequired",
                "A natural-language administrative request is required.");

        cancellationToken.ThrowIfCancellationRequested();
        var resolution = await _resolver.ResolveAsync(userRequest, taskCatalog, cancellationToken)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        if (resolution is null)
            return Reject(string.Empty, "IntentResolutionMissing",
                "The intent resolver did not return a result.");

        return resolution.Status switch
        {
            IntentResolutionStatus.Proposal when resolution.Proposal is not null =>
                AdministrativeTaskPlanner.Plan(taskCatalog, capabilityCatalog, resolution.Proposal),

            IntentResolutionStatus.Proposal =>
                Reject(string.Empty, "IntentProposalMissing",
                    "The intent resolver marked a proposal but did not provide one."),

            IntentResolutionStatus.ClarificationRequired =>
                new TaskPlanResult(TaskPlanStatus.ClarificationRequired,
                    resolution.Proposal?.TaskId ?? string.Empty, null, null,
                    resolution.ClarifyingQuestions ?? [], []),

            IntentResolutionStatus.Unsupported =>
                Reject(resolution.Proposal?.TaskId ?? string.Empty, "IntentUnsupported",
                    "The request does not match a supported administrative task."),

            _ => Reject(string.Empty, "IntentResolutionInvalid",
                "The intent resolver returned an unsupported resolution status.")
        };
    }

    private static TaskPlanResult Reject(string taskId, string code, string message) =>
        new(TaskPlanStatus.Rejected, taskId, null, null, [],
            [new ValidationIssue(code, message)]);
}
