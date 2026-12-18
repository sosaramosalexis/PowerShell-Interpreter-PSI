using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Restricts an existing authorization policy to an exact set of scalar arguments.</summary>
public sealed class ArgumentRestrictedAuthorizer : IOperationAuthorizer
{
    private readonly IOperationAuthorizer _inner;
    private readonly Dictionary<string, JsonElement> _expected;

    public ArgumentRestrictedAuthorizer(IOperationAuthorizer inner, IReadOnlyDictionary<string, JsonElement> expected)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        ArgumentNullException.ThrowIfNull(expected);
        _expected = new(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in expected)
        {
            if (string.IsNullOrWhiteSpace(name) || !IsScalar(value.ValueKind))
                throw new ArgumentException("Expected arguments must have names and scalar JSON values.", nameof(expected));
            _expected.Add(name, value.Clone());
        }
    }

    private static bool IsScalar(JsonValueKind kind) => kind is JsonValueKind.String or
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null;

    public AuthorizationResult Authorize(ValidatedOperation operation, string callerId)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var decision = _inner.Authorize(operation, callerId);
        if (decision?.Decision != AuthorizationDecision.Allowed)
            return new(AuthorizationDecision.Denied, decision?.Reason ?? "Authorization unavailable.");

        if (operation.Arguments.Count != _expected.Count)
            return new(AuthorizationDecision.Denied, "Argument set does not match.");

        foreach (var (name, expected) in _expected)
        {
            if (!operation.Arguments.TryGetValue(name, out var actual) || actual.ValueKind != expected.ValueKind ||
                !string.Equals(actual.GetRawText(), expected.GetRawText(), StringComparison.Ordinal))
                return new(AuthorizationDecision.Denied, "Argument value does not match.");
        }
        return new(AuthorizationDecision.Allowed, "Explicit arguments matched.");
    }
}
