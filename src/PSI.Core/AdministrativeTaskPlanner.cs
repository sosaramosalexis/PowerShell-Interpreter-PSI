using System.Text.Json;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// Validates a task proposal against curated task metadata and discovered PowerShell
/// capabilities, then produces a normal validated operation. It does not interpret
/// natural language, authorize, or execute.
/// </summary>
public static class AdministrativeTaskPlanner
{
    public static TaskPlanResult Plan(
        AdministrativeTaskCatalog taskCatalog,
        CapabilityCatalog capabilityCatalog,
        TaskProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(taskCatalog);
        ArgumentNullException.ThrowIfNull(capabilityCatalog);
        ArgumentNullException.ThrowIfNull(proposal);

        if (string.IsNullOrWhiteSpace(proposal.TaskId))
            return Reject(proposal.TaskId ?? string.Empty, "TaskIdRequired", "A task identifier is required.");
        if (proposal.Inputs is null)
            return Reject(proposal.TaskId, "TaskInputsRequired", "Task inputs must be provided as an object.");

        var matches = taskCatalog.Tasks
            .Where(task => string.Equals(task.TaskId, proposal.TaskId, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (matches.Length == 0)
            return Reject(proposal.TaskId, "TaskNotFound", "The requested administrative task is not in the task catalog.");
        if (matches.Length > 1)
            return Reject(proposal.TaskId, "TaskIdAmbiguous", "The task catalog contains duplicate task identifiers.");

        var task = matches[0];
        if (task.Inputs is null || task.Capability?.Parameters is null)
            return Reject(task.TaskId, "TaskDefinitionInvalid", "The task definition is incomplete.");

        var inputDefinitions = new Dictionary<string, TaskInputDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var input in task.Inputs)
        {
            if (string.IsNullOrWhiteSpace(input.Name) || !inputDefinitions.TryAdd(input.Name, input))
                return Reject(task.TaskId, "TaskDefinitionInvalid", "The task contains an invalid or duplicate input definition.");
        }

        foreach (var supplied in proposal.Inputs.Keys)
            if (!inputDefinitions.ContainsKey(supplied))
                return Reject(task.TaskId, "UnexpectedTaskInput",
                    $"Input '{supplied}' is not accepted by task '{task.TaskId}'.", supplied);

        var missing = task.Inputs
            .Where(input => input.Required &&
                (!TryGetInput(proposal.Inputs, input.Name, out var value) || value.ValueKind == JsonValueKind.Null))
            .Select(input => input.Name)
            .ToArray();
        if (missing.Length > 0)
            return new TaskPlanResult(TaskPlanStatus.ClarificationRequired, task.TaskId,
                task.RiskClass, null, missing, []);

        foreach (var supplied in proposal.Inputs)
        {
            var definition = inputDefinitions[supplied.Key];
            if (!MatchesTaskInputType(supplied.Value, definition.Type))
                return Reject(task.TaskId, "TaskInputTypeMismatch",
                    $"Input '{definition.Name}' must be of type '{definition.Type}'.", definition.Name);
        }

        var operationArguments = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var binding in task.Capability.Parameters)
        {
            if (string.IsNullOrWhiteSpace(binding.ParameterName))
                return Reject(task.TaskId, "TaskDefinitionInvalid", "A capability parameter binding has no parameter name.");

            var hasInput = !string.IsNullOrWhiteSpace(binding.InputName);
            var hasConstant = binding.ConstantValue.HasValue;
            if (hasInput == hasConstant)
                return Reject(task.TaskId, "TaskDefinitionInvalid",
                    $"Binding for '{binding.ParameterName}' must define exactly one input or constant value.");

            JsonElement value;
            if (hasInput)
            {
                if (!inputDefinitions.ContainsKey(binding.InputName!))
                    return Reject(task.TaskId, "TaskDefinitionInvalid",
                        $"Binding references unknown task input '{binding.InputName}'.");
                if (!TryGetInput(proposal.Inputs, binding.InputName!, out value))
                    continue;
            }
            else
            {
                value = binding.ConstantValue!.Value;
            }

            if (!operationArguments.TryAdd(binding.ParameterName, value.Clone()))
                return Reject(task.TaskId, "TaskDefinitionInvalid",
                    $"Multiple task bindings target parameter '{binding.ParameterName}'.");
        }

        var validation = OperationValidator.Validate(capabilityCatalog,
            new OperationRequest(task.Capability.CommandName, operationArguments,
                task.Capability.ModuleName, task.Capability.ParameterSetName));

        if (!validation.IsValid || validation.Operation is null)
            return new TaskPlanResult(TaskPlanStatus.Rejected, task.TaskId, task.RiskClass,
                null, [], validation.Issues);

        return new TaskPlanResult(TaskPlanStatus.Ready, task.TaskId, task.RiskClass,
            validation.Operation, [], []);
    }

    private static bool TryGetInput(Dictionary<string, JsonElement> inputs, string name, out JsonElement value)
    {
        foreach (var input in inputs)
        {
            if (string.Equals(input.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                value = input.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static bool MatchesTaskInputType(JsonElement value, TaskInputType type) =>
        type switch
        {
            TaskInputType.String => value.ValueKind == JsonValueKind.String,
            TaskInputType.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            TaskInputType.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            TaskInputType.StringArray => value.ValueKind == JsonValueKind.Array &&
                value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String),
            _ => false
        };

    private static TaskPlanResult Reject(string taskId, string code, string message, string? parameterName = null) =>
        new(TaskPlanStatus.Rejected, taskId, null, null, [],
            [new ValidationIssue(code, message, parameterName)]);
}
