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
            return ExecutionResult.SubmissionRejected();

        // Authorization provider failures remain exceptional and never invoke the executor.
        var authorization = _authorizer.Authorize(operation, callerId);
        if (authorization?.Decision != AuthorizationDecision.Allowed)
            return ExecutionResult.AuthorizationDenied();

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var result = await _executor.ExecuteAsync(operation, cancellationToken).ConfigureAwait(false);
            // Do not pass adapter-supplied diagnostic text through this public boundary.
            return result is null || !result.Succeeded
                ? ExecutionResult.Failure(result?.ErrorCode ?? "execution_failed")
                : ExecutionResult.Success(result.Output);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Preserve cooperative cancellation semantics and the caller's token.
            throw;
        }
        catch (Exception)
        {
            // Exception messages and stack details may contain secrets or infrastructure data.
            return ExecutionResult.Failure();
        }
    }
}
