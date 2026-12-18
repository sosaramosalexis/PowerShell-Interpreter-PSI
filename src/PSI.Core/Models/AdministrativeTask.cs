using System.Text.Json;

namespace PSI.Core.Models;

public enum TaskInputType { String, Boolean, Integer, StringArray }
public enum TaskRiskClass { ReadOnly, Low, Elevated, High }

public sealed record TaskInputDefinition(string Name, string Description, TaskInputType Type, bool Required);
public sealed record TaskParameterBinding(string ParameterName, string? InputName, JsonElement? ConstantValue);
public sealed record TaskCapabilityBinding(string CommandName, string ModuleName, string? ParameterSetName, TaskParameterBinding[] Parameters);

/// <summary>A curated administrative outcome backed by discovered PowerShell capabilities.</summary>
public sealed record AdministrativeTaskDefinition(
    string TaskId,
    string Platform,
    string Name,
    string IntentDescription,
    TaskRiskClass RiskClass,
    TaskInputDefinition[] Inputs,
    TaskCapabilityBinding Capability,
    string[] RequiredPermissions,
    string[] OutputProperties);

public sealed record AdministrativeTaskCatalog(string SchemaVersion, AdministrativeTaskDefinition[] Tasks);

/// <summary>Untrusted structured proposal produced by an intent resolver.</summary>
public sealed record TaskProposal(string TaskId, Dictionary<string, JsonElement> Inputs);

public enum TaskPlanStatus { Ready, ClarificationRequired, Rejected }

public sealed record TaskPlanResult(
    TaskPlanStatus Status,
    string TaskId,
    TaskRiskClass? RiskClass,
    ValidatedOperation? Operation,
    string[] MissingInputs,
    ValidationIssue[] Issues);
