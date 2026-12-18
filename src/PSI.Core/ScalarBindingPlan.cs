using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Data-only binding plan. Does not construct or invoke a script.</summary>
public sealed class ScalarBindingPlan
{
    public string CommandName { get; }
    public string? ModuleName { get; }
    public string ParameterSetName { get; }
    public IReadOnlyDictionary<string, object?> Parameters { get; }

    private ScalarBindingPlan(ValidatedOperation operation, Dictionary<string, object?> parameters)
    {
        CommandName = operation.CommandName;
        ModuleName = operation.ModuleName;
        ParameterSetName = operation.ParameterSetName;
        Parameters = new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(parameters);
    }

    public static ScalarBindingPlan Create(ValidatedOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in operation.Arguments)
        {
            object? scalar = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
                _ => throw new NotSupportedException("Only strings, booleans, null and signed 64-bit integers are supported.")
            };
            parameters.Add(name, scalar);
        }
        return new ScalarBindingPlan(operation, parameters);
    }
}
