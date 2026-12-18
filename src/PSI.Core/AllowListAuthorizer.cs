using PSI.Core.Models;

namespace PSI.Core;

/// <summary>One explicit grant. Null module matches only an unqualified operation.</summary>
public sealed record OperationGrant(string CallerId, string CommandName, string? ModuleName, string ParameterSetName);

/// <summary>Exact grants only; an empty policy denies all operations.</summary>
public sealed class AllowListAuthorizer : IOperationAuthorizer
{
    private readonly OperationGrant[] _grants;

    public AllowListAuthorizer(IEnumerable<OperationGrant> grants)
    {
        ArgumentNullException.ThrowIfNull(grants);
        _grants = grants.ToArray();
        foreach (var grant in _grants)
        {
            if (grant is null || string.IsNullOrWhiteSpace(grant.CallerId) ||
                string.IsNullOrWhiteSpace(grant.CommandName) ||
                string.IsNullOrWhiteSpace(grant.ParameterSetName) ||
                (grant.ModuleName is not null && string.IsNullOrWhiteSpace(grant.ModuleName)))
                throw new ArgumentException("Grants must contain explicit identities and command metadata.", nameof(grants));
        }
    }

    public AuthorizationResult Authorize(ValidatedOperation operation, string callerId)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (string.IsNullOrWhiteSpace(callerId))
            return new(AuthorizationDecision.Denied, "Caller identity missing.");

        bool allowed = _grants.Any(grant =>
            string.Equals(grant.CallerId, callerId, StringComparison.Ordinal) &&
            string.Equals(grant.CommandName, operation.CommandName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(grant.ModuleName, operation.ModuleName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(grant.ParameterSetName, operation.ParameterSetName, StringComparison.OrdinalIgnoreCase));
        return allowed
            ? new(AuthorizationDecision.Allowed, "Explicit grant matched.")
            : new(AuthorizationDecision.Denied, "No matching grant.");
    }
}
