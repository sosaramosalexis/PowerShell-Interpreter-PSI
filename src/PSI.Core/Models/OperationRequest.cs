using System.Text.Json;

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
public sealed record ValidatedOperation(
    string CommandName,
    string? ModuleName,
    string ParameterSetName,
    Dictionary<string, JsonElement> Arguments);

public sealed record OperationValidationResult(
    bool IsValid,
    ValidatedOperation? Operation,
    ValidationIssue[] Issues);