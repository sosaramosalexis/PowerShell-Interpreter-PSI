using System.Runtime.CompilerServices;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Coordinates authorization before invoking an injected executor.
/// Each ValidatedOperation instance is a single-use submission to this coordinator.
/// Create a new validated operation for a deliberate retry or repeat execution.
/// </summary>
public sealed class OperationCoordinator(IOperationAuthorizer authorizer, IOperationExecutor executor)
{
    private readonly IOperationAuthorizer _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
    private readonly IOperationExecutor _executor = executor ?? throw new ArgumentNullException(nameof(executor));
    private readonly ConditionalWeakTable<ValidatedOperation, object> _submittedOperations = new();

    public async Task<ExecutionResult> RunAsync(ValidatedOperation operation, string callerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(callerId);
        cancellationToken.ThrowIfCancellationRequested();

        // Claim before authorization so concurrent or repeated submissions cannot pass the gate.
        // A denied, failed, or cancelled attempt consumes this operation instance by design.
        if (!_submittedOperations.TryAdd(operation, new object()))
            return new(false, null, "This operation instance has already been submitted.");

        // Authorization exceptions propagate without invoking the executor.
        var authorization = _authorizer.Authorize(operation, callerId);
        if (authorization?.Decision != AuthorizationDecision.Allowed)
            return new(false, null, authorization?.Reason ?? "Authorization unavailable.");

        cancellationToken.ThrowIfCancellationRequested();
        // Cancellation during execution is delegated to the executor through the same token.
        return await _executor.ExecuteAsync(operation, cancellationToken).ConfigureAwait(false);
    }
}
