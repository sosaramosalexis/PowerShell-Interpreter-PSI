using System.Collections.ObjectModel;
using System.Text.Json;

namespace PSI.Core.Models;

/// <summary>Structured operation data crossing the PSI/Executioner boundary.</summary>
public sealed class ExecutionerOperation
{
    public string CommandName { get; }
    public string? ModuleName { get; }
    public string ParameterSetName { get; }
    public IReadOnlyDictionary<string, JsonElement> Arguments { get; }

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
        var copy = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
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
    int ProtocolVersion,
    string CorrelationId,
    ExecutionerOperation Operation);

public enum ExecutionerOutcome
{
    Succeeded = 0,
    AuthorizationDenied = 1,
    SubmissionRejected = 2,
    Failed = 3
}

/// <summary>Safe, structured response metadata. Diagnostics and secrets are not represented.</summary>
public sealed record ExecutionerResponseEnvelope(
    string CorrelationId,
    ExecutionerOutcome Outcome,
    string? Output = null,
    string? ErrorCode = null,
    string? Error = null);
