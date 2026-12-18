using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Authorization is independent of catalog validation.</summary>
public enum AuthorizationDecision
{
    Denied = 0,
    Allowed = 1
}

public sealed record AuthorizationResult(AuthorizationDecision Decision, string Reason);

/// <summary>Implementations must evaluate the caller and applicable policy.</summary>
public interface IOperationAuthorizer
{
    AuthorizationResult Authorize(ValidatedOperation operation, string callerId);
}

/// <summary>Default policy until an explicit authorization provider is configured.</summary>
public sealed class DenyAllAuthorizer : IOperationAuthorizer
{
    public AuthorizationResult Authorize(ValidatedOperation operation, string callerId)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new(AuthorizationDecision.Denied, "No authorization policy configured.");
    }
}

/// <summary>Execution adapter contract only. No implementation is registered.</summary>
public interface IOperationExecutor
{
    Task<ExecutionResult> ExecuteAsync(ValidatedOperation operation, CancellationToken cancellationToken);
}

public sealed record ExecutionResult(bool Succeeded, string? Output, string? Error);
