using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Validates the public shape of a protocol request; it does not authorize or execute it.</summary>
public static class ExecutionerProtocolValidator
{
    public const int CurrentProtocolVersion = 1;
    public const int MaximumCorrelationIdLength = 128;

    public static OperationValidationResult Validate(ExecutionerRequestEnvelope? request)
    {
        if (request is null)
            return Invalid("RequestRequired", "An Executioner request is required.");

        if (request.ProtocolVersion != CurrentProtocolVersion)
            return Invalid("UnsupportedProtocolVersion",
                $"Protocol version '{request.ProtocolVersion}' is not supported.");

        if (string.IsNullOrWhiteSpace(request.CorrelationId) ||
            request.CorrelationId.Length > MaximumCorrelationIdLength ||
            request.CorrelationId.Any(char.IsControl))
            return Invalid("InvalidCorrelationId",
                "A non-empty correlation ID of at most 128 printable characters is required.");

        if (request.Operation is null)
            return Invalid("OperationRequired", "A structured operation is required.");

        if (string.IsNullOrWhiteSpace(request.Operation.CommandName))
            return Invalid("CommandNameRequired", "A command name is required.");

        if (string.IsNullOrWhiteSpace(request.Operation.ParameterSetName))
            return Invalid("ParameterSetRequired", "A parameter set name is required.");

        if (request.Operation.Arguments is null)
            return Invalid("ArgumentsRequired", "Operation arguments must be provided.");

        if (request.Operation.Arguments.Keys.Any(string.IsNullOrWhiteSpace))
            return Invalid("InvalidArgumentName", "Argument names must not be empty.");

        return new OperationValidationResult(
            true,
            new ValidatedOperation(
                request.Operation.CommandName,
                request.Operation.ModuleName,
                request.Operation.ParameterSetName,
                request.Operation.Arguments),
            []);
    }

    private static OperationValidationResult Invalid(string code, string message) =>
        new(false, null, [new ValidationIssue(code, message)]);
}
