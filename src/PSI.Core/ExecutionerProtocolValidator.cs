using PSI.Core.Models;

namespace PSI.Core;

/// <summary>Validates the public shape of a protocol request; it does not authorize or execute it.</summary>
public static class ExecutionerProtocolValidator
{
    public const int CurrentProtocolVersion = 1;
    public const int MaximumCorrelationIdLength = 128;
    public const int MaximumOperationNameLength = 256;
    public const int MaximumArgumentCount = 128;

    public static OperationValidationResult Validate(ExecutionerRequestEnvelope? request)
    {
        if (request is null)
            return Invalid("RequestRequired", "An Executioner request is required.");

        if (request.ProtocolVersion != CurrentProtocolVersion)
            return Invalid("UnsupportedProtocolVersion",
                $"Protocol version '{request.ProtocolVersion}' is not supported.");

        if (!IsValidCorrelationId(request.CorrelationId))
            return Invalid("InvalidCorrelationId",
                "A correlation ID must contain 1 to 128 visible ASCII characters without whitespace.");

        if (request.Operation is null)
            return Invalid("OperationRequired", "A structured operation is required.");

        if (string.IsNullOrWhiteSpace(request.Operation.CommandName))
            return Invalid("CommandNameRequired", "A command name is required.");
        if (!HasValidName(request.Operation.CommandName))
            return Invalid("CommandNameInvalid",
                "A command name must contain at most 256 printable characters.");

        if (request.Operation.ModuleName is not null &&
            !HasValidName(request.Operation.ModuleName))
            return Invalid("ModuleNameInvalid",
                "A module name must be non-empty when provided and at most 256 characters.");

        if (string.IsNullOrWhiteSpace(request.Operation.ParameterSetName))
            return Invalid("ParameterSetRequired", "A parameter set name is required.");
        if (!HasValidName(request.Operation.ParameterSetName))
            return Invalid("ParameterSetInvalid",
                "A parameter set name must contain at most 256 printable characters.");

        if (request.Operation.Arguments is null)
            return Invalid("ArgumentsRequired", "Operation arguments must be provided.");

        if (request.Operation.Arguments.Count > MaximumArgumentCount)
            return Invalid("TooManyArguments",
                $"At most {MaximumArgumentCount} operation arguments are allowed.");

        if (request.Operation.Arguments.Keys.Any(key => !HasValidName(key)))
            return Invalid("InvalidArgumentName",
                "Argument names must contain 1 to 256 printable characters.");

        var argumentNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (request.Operation.Arguments.Keys.Any(key => !argumentNames.Add(key)))
            return Invalid("DuplicateArgumentName",
                "Argument names must be unique without regard to letter casing.");

        return new OperationValidationResult(
            true,
            new ValidatedOperation(
                request.Operation.CommandName,
                request.Operation.ModuleName,
                request.Operation.ParameterSetName,
                request.Operation.Arguments),
            []);
    }

    internal static bool IsValidCorrelationId(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= MaximumCorrelationIdLength &&
        value.All(character => character is >= '!' and <= '~');

    private static bool HasValidName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= MaximumOperationNameLength &&
        !value.Any(char.IsControl);

    private static OperationValidationResult Invalid(string code, string message) =>
        new(false, null, [new ValidationIssue(code, message)]);
}
