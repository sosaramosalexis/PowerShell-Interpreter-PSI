using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PSI.Core.Models;

/// <summary>Structured operation data crossing the PSI/Executioner boundary.</summary>
public sealed class ExecutionerOperation
{
    [JsonRequired]
    public string CommandName { get; init; }
    public string? ModuleName { get; init; }
    [JsonRequired]
    public string ParameterSetName { get; init; }
    [JsonRequired]
    public IReadOnlyDictionary<string, JsonElement> Arguments { get; init; }

    public ExecutionerOperation(
        string commandName,
        string? moduleName,
        string parameterSetName,
        IReadOnlyDictionary<string, JsonElement> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        CommandName = commandName;
        ModuleName = moduleName;
        ParameterSetName = parameterSetName;
        // Preserve original keys so the protocol validator can reject case-insensitive
        // collisions with a stable validation error instead of failing during copying.
        var copy = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var argument in arguments)
            copy.Add(argument.Key, argument.Value.Clone());
        Arguments = new ReadOnlyDictionary<string, JsonElement>(copy);
    }

    public static ExecutionerOperation FromValidatedOperation(ValidatedOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new ExecutionerOperation(
            operation.CommandName,
            operation.ModuleName,
            operation.ParameterSetName,
            operation.Arguments);
    }
}

/// <summary>
/// Versioned protocol envelope. Authentication and target context are deliberately
/// excluded; a trusted transport/host must bind those out-of-band.
/// </summary>
public sealed record ExecutionerRequestEnvelope(
    [property: JsonRequired] int ProtocolVersion,
    [property: JsonRequired] string CorrelationId,
    [property: JsonRequired] ExecutionerOperation Operation);

public enum ExecutionerOutcome
{
    Succeeded = 0,
    AuthorizationDenied = 1,
    SubmissionRejected = 2,
    Failed = 3
}

/// <summary>Safe, structured response metadata. Diagnostics and secrets are not represented.</summary>
public sealed record ExecutionerResponseEnvelope(
    [property: JsonRequired] string CorrelationId,
    [property: JsonRequired] ExecutionerOutcome Outcome,
    string? Output = null,
    string? ErrorCode = null,
    string? Error = null);
