using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Coordinates authorization before invoking an injected executor.</summary>
public sealed class OperationCoordinator(IOperationAuthorizer authorizer, IOperationExecutor executor)
{
    private readonly IOperationAuthorizer _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
    private readonly IOperationExecutor _executor = executor ?? throw new ArgumentNullException(nameof(executor));

    public async Task<ExecutionResult> RunAsync(ValidatedOperation operation, string callerId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(callerId);
        cancellationToken.ThrowIfCancellationRequested();

        // Authorization exceptions propagate without invoking the executor.
        var authorization = _authorizer.Authorize(operation, callerId);
        if (authorization?.Decision != AuthorizationDecision.Allowed)
            return new(false, null, authorization?.Reason ?? "Authorization unavailable.");

        cancellationToken.ThrowIfCancellationRequested();
        return await _executor.ExecuteAsync(operation, cancellationToken).ConfigureAwait(false);
    }
}
