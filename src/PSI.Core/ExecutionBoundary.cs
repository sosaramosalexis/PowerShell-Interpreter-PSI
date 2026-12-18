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

/// <summary>Stable outcome categories for a coordinated operation submission.</summary>
public enum ExecutionStatus
{
    Succeeded = 0,
    AuthorizationDenied = 1,
    SubmissionRejected = 2,
    Failed = 3
}

/// <summary>
/// Structured outcome. Error contains a safe, caller-facing message; implementation
/// exceptions and sensitive diagnostic details must never be placed in this result.
/// Cancellation remains represented by OperationCanceledException.
/// </summary>
public sealed record ExecutionResult
{
    public ExecutionStatus Status { get; init; }
    public string? Output { get; init; }
    public string? Error { get; init; }
    public string? ErrorCode { get; init; }
    public bool Succeeded => Status == ExecutionStatus.Succeeded;

    public ExecutionResult(bool succeeded, string? output, string? error)
        : this(succeeded ? ExecutionStatus.Succeeded : ExecutionStatus.Failed,
            output, error, succeeded ? null : "execution_failed")
    {
    }

    public ExecutionResult(ExecutionStatus status, string? output, string? error, string? errorCode = null)
    {
        Status = status;
        Output = output;
        Error = error;
        ErrorCode = errorCode;
    }

    public static ExecutionResult Success(string? output = null) =>
        new(ExecutionStatus.Succeeded, output, null);

    public static ExecutionResult AuthorizationDenied() =>
        new(ExecutionStatus.AuthorizationDenied, null,
            "The operation is not authorized.", "authorization_denied");

    public static ExecutionResult SubmissionRejected() =>
        new(ExecutionStatus.SubmissionRejected, null,
            "This operation instance has already been submitted.", "submission_already_used");

    public static ExecutionResult Failure(string errorCode = "execution_failed") =>
        new(ExecutionStatus.Failed, null, "Execution failed.", errorCode);
}
