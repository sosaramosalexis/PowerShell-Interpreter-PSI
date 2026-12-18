using System.Text.Json;
using System.Text.Json.Serialization;
using PSI.Core.Models;

namespace PSI.Core;

/// <summary>
/// JSON wire-format support for the versioned PSI/Executioner protocol.
/// Deserialization validates the envelope before returning it; this class
/// never authorizes or executes an operation.
/// </summary>
public static class ExecutionerProtocolJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string SerializeRequest(ExecutionerRequestEnvelope request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validation = ExecutionerProtocolValidator.Validate(request);
        if (!validation.IsValid)
            throw new ArgumentException(validation.Issues[0].Message, nameof(request));

        return JsonSerializer.Serialize(request, Options);
    }

    public static ExecutionerRequestEnvelope DeserializeRequest(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        RejectDuplicateProperties(root);
        RequireProperties(root, "protocolVersion", "correlationId", "operation");
        if (root.GetProperty("operation").ValueKind == JsonValueKind.Object)
            RequireProperties(root.GetProperty("operation"),
                "commandName", "parameterSetName", "arguments");

        var request = JsonSerializer.Deserialize<ExecutionerRequestEnvelope>(json, Options)
            ?? throw new JsonException("Executioner request cannot be null.");

        var validation = ExecutionerProtocolValidator.Validate(request);
        if (!validation.IsValid)
            throw new JsonException(validation.Issues[0].Message);

        return request;
    }

    public static string SerializeResponse(ExecutionerResponseEnvelope response)
    {
        ArgumentNullException.ThrowIfNull(response);
        ValidateResponse(response);
        return JsonSerializer.Serialize(response, Options);
    }

    public static ExecutionerResponseEnvelope DeserializeResponse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        RejectDuplicateProperties(document.RootElement);
        RequireProperties(document.RootElement, "correlationId", "outcome");

        var response = JsonSerializer.Deserialize<ExecutionerResponseEnvelope>(json, Options)
            ?? throw new JsonException("Executioner response cannot be null.");
        ValidateResponse(response);
        return response;
    }

    // JSON permits duplicate member names, but consumers can interpret them
    // differently. Reject them at every depth before deserialization so the
    // same request cannot have parser-dependent meanings across transports.
    private static void RejectDuplicateProperties(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                        throw new JsonException("Duplicate protocol property names are not allowed.");
                    RejectDuplicateProperties(property.Value);
                }
                break;
            }
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    RejectDuplicateProperties(item);
                break;
        }
    }

    private static void RequireProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new JsonException("Protocol object is invalid.");

        foreach (var name in names)
        {
            if (!element.TryGetProperty(name, out _))
                throw new JsonException($"Required protocol field '{name}' is missing.");
        }
    }

    private static void ValidateResponse(ExecutionerResponseEnvelope response)
    {
        if (string.IsNullOrWhiteSpace(response.CorrelationId) ||
            response.CorrelationId.Length > ExecutionerProtocolValidator.MaximumCorrelationIdLength ||
            response.CorrelationId.Any(char.IsControl))
            throw new JsonException("Response correlation ID is invalid.");

        if (!Enum.IsDefined(response.Outcome))
            throw new JsonException("Response outcome is invalid.");

        if (response.Outcome == ExecutionerOutcome.Succeeded &&
            (response.ErrorCode is not null || response.Error is not null))
            throw new JsonException("A successful response cannot contain an error.");

        if (response.Outcome != ExecutionerOutcome.Succeeded &&
            response.Output is not null)
            throw new JsonException("A non-success response cannot expose output.");
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = false
        };
        options.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        return options;
    }
}
