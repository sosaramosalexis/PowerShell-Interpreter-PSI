using System.Globalization;
using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Validates structured command proposals against discovered catalog metadata.
/// This class does not invoke PowerShell or make authorization decisions.
/// </summary>
public static class OperationValidator
{
    public static OperationValidationResult Validate(
        CapabilityCatalog catalog,
        OperationRequest request)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.CommandName))
            return Invalid("CommandNameRequired", "A command name is required.");

        if (request.Arguments is null)
            return Invalid("ArgumentsRequired", "Arguments must be provided as an object.");

        var matches = CatalogSearch.Inspect(catalog, request.CommandName, request.ModuleName);
        if (matches.Length == 0)
            return Invalid("CommandNotFound", $"Command '{request.CommandName}' was not found in the catalog.");
        if (matches.Length > 1)
            return Invalid("CommandAmbiguous", $"Command '{request.CommandName}' exists in multiple modules. Specify ModuleName.");

        var capability = matches[0];
        if (capability.ParameterSets.Length == 0)
            return Invalid("ParameterMetadataUnavailable",
                $"Parameter metadata for '{capability.Name}' is unavailable; PSI cannot validate this request.");

        var parameterSets = capability.ParameterSets;
        if (!string.IsNullOrWhiteSpace(request.ParameterSetName))
        {
            parameterSets = parameterSets
                .Where(set => string.Equals(set.Name, request.ParameterSetName, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (parameterSets.Length == 0)
                return Invalid("ParameterSetNotFound",
                    $"Parameter set '{request.ParameterSetName}' does not exist for '{capability.Name}'.");
        }

        var evaluations = parameterSets.Select(set => Evaluate(set, request.Arguments)).ToArray();
        var valid = evaluations.Where(result => result.Issues.Length == 0).ToArray();

        if (valid.Length > 1)
        {
            return new OperationValidationResult(false, null,
            [
                new ValidationIssue("ParameterSetAmbiguous",
                    $"The supplied arguments match multiple parameter sets for '{capability.Name}'. Specify ParameterSetName.")
            ]);
        }

        if (valid.Length == 0)
        {
            var best = evaluations
                .OrderBy(result => result.Issues.Length)
                .ThenBy(result => result.Set.Name, StringComparer.OrdinalIgnoreCase)
                .First();
            return new OperationValidationResult(false, null, best.Issues);
        }

        var selected = valid[0];
        return new OperationValidationResult(true,
            new ValidatedOperation(
                capability.Name,
                capability.Module?.Name,
                selected.Set.Name,
                selected.Arguments),
            []);
    }

    private static Evaluation Evaluate(ParameterSet set, Dictionary<string, JsonElement> supplied)
    {
        var issues = new List<ValidationIssue>();
        var parameters = new Dictionary<string, ParameterInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var parameter in set.Parameters)
        {
            parameters[parameter.Name] = parameter;
            foreach (var alias in parameter.Aliases)
                if (!string.IsNullOrWhiteSpace(alias))
                    parameters.TryAdd(alias, parameter);
        }

        var normalized = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var argument in supplied)
        {
            if (!parameters.TryGetValue(argument.Key, out var parameter))
            {
                issues.Add(new ValidationIssue("UnknownParameter",
                    $"Parameter '{argument.Key}' is not valid in parameter set '{set.Name}'.", argument.Key));
                continue;
            }

            if (normalized.ContainsKey(parameter.Name))
            {
                issues.Add(new ValidationIssue("DuplicateParameter",
                    $"Parameter '{parameter.Name}' was supplied more than once by name or alias.", parameter.Name));
                continue;
            }

            if (!MatchesType(argument.Value, parameter.Type))
            {
                issues.Add(new ValidationIssue("ParameterTypeMismatch",
                    $"Value for '{parameter.Name}' is not compatible with discovered type '{parameter.Type}'.",
                    parameter.Name));
                continue;
            }

            normalized[parameter.Name] = argument.Value.Clone();
        }

        foreach (var parameter in set.Parameters.Where(parameter => parameter.Mandatory))
        {
            if (!normalized.ContainsKey(parameter.Name))
                issues.Add(new ValidationIssue("MissingRequiredParameter",
                    $"Required parameter '{parameter.Name}' was not supplied.", parameter.Name));
        }

        return new Evaluation(set, normalized, issues.ToArray());
    }

    private static bool MatchesType(JsonElement value, string typeName)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return !IsKnownValueType(typeName);

        var type = typeName.Trim();
        if (type.EndsWith("[]", StringComparison.Ordinal))
        {
            if (value.ValueKind != JsonValueKind.Array)
                return false;

            var elementType = type[..^2];
            return value.EnumerateArray().All(item => MatchesType(item, elementType));
        }

        return type switch
        {
            "System.String" or "System.Char" => value.ValueKind == JsonValueKind.String,
            "System.Boolean" or "System.Management.Automation.SwitchParameter" =>
                value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or
            "System.Int32" or "System.UInt32" or "System.Int64" or "System.UInt64" =>
                value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "System.Single" or "System.Double" or "System.Decimal" =>
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out _),
            "System.DateTime" or "System.DateTimeOffset" or "System.Guid" =>
                value.ValueKind == JsonValueKind.String,
            "System.Object" or "System.Management.Automation.PSObject" => true,
            _ => true // Unknown/custom PowerShell types are not rejected on guessed rules.
        };
    }

    private static bool IsKnownValueType(string typeName) =>
        typeName is "System.Boolean" or "System.Byte" or "System.SByte" or
        "System.Int16" or "System.UInt16" or "System.Int32" or "System.UInt32" or
        "System.Int64" or "System.UInt64" or "System.Single" or "System.Double" or
        "System.Decimal" or "System.Char" or "System.DateTime" or "System.DateTimeOffset" or
        "System.Guid" or "System.Management.Automation.SwitchParameter";

    private static OperationValidationResult Invalid(string code, string message) =>
        new(false, null, [new ValidationIssue(code, message)]);

    private sealed record Evaluation(
        ParameterSet Set,
        Dictionary<string, JsonElement> Arguments,
        ValidationIssue[] Issues);
}