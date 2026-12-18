using PSI.Core.Models;

namespace PSI.Core;

public sealed record AuthorizationAuditEvent(DateTimeOffset Timestamp, string CallerId,
    string CommandName, string? ModuleName, string ParameterSetName, AuthorizationDecision Decision);

public interface IAuthorizationAuditSink
{
    void Write(AuthorizationAuditEvent entry);
}

/// <summary>Records decisions without argument values. Sink failures propagate (fail closed).</summary>
public sealed class AuditedAuthorizer(IOperationAuthorizer inner, IAuthorizationAuditSink sink) : IOperationAuthorizer
{
    private readonly IOperationAuthorizer _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly IAuthorizationAuditSink _sink = sink ?? throw new ArgumentNullException(nameof(sink));

    public AuthorizationResult Authorize(ValidatedOperation operation, string callerId)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var result = _inner.Authorize(operation, callerId);
        var decision = result?.Decision == AuthorizationDecision.Allowed
            ? AuthorizationDecision.Allowed : AuthorizationDecision.Denied;
        _sink.Write(new(DateTimeOffset.UtcNow, callerId, operation.CommandName,
            operation.ModuleName, operation.ParameterSetName, decision));
        return result ?? new(AuthorizationDecision.Denied, "Authorization unavailable.");
    }
}
