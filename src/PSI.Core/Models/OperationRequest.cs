using System.Text.Json;
using System.Collections.ObjectModel;

namespace PSI.Core.Models;

/// <summary>
/// A structured proposal to use a discovered command. This is data only;
/// it is never interpreted as a PowerShell script.
/// </summary>
public sealed record OperationRequest(
    string CommandName,
    Dictionary<string, JsonElement> Arguments,
    string? ModuleName = null,
    string? ParameterSetName = null);

public sealed record ValidationIssue(string Code, string Message, string? ParameterName = null);

/// <summary>
/// A normalized, validated operation description. It is not an authorization
/// decision and cannot execute itself.
/// </summary>
public sealed class ValidatedOperation
{
    public string CommandName { get; }
    public string? ModuleName { get; }
    public string ParameterSetName { get; }
    public IReadOnlyDictionary<string, JsonElement> Arguments { get; }

    public ValidatedOperation(string commandName, string? moduleName, string parameterSetName,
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
}

public sealed record OperationValidationResult(
    bool IsValid,
    ValidatedOperation? Operation,
    ValidationIssue[] Issues);