using System.Text;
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
    public const int MaximumPayloadBytes = 1_048_576;
    public const int MaximumJsonDepth = 32;

    public const int MaximumErrorCodeLength = 128;
    public const int MaximumErrorMessageLength = 1024;
    public const int MaximumOutputLength = 262_144;

    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string SerializeRequest(ExecutionerRequestEnvelope request)
    {
        ArgumentNullException.ThrowIfNull(request);
        OperationValidationResult validation;
        try
        {
            validation = ExecutionerProtocolValidator.Validate(request);
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            InvalidOperationException or
            NotSupportedException or
            NullReferenceException)
        {
            // Validation may defensively copy nested JSON values. Normalize
            // malformed in-memory model state at the outbound protocol boundary.
            throw new JsonException("Protocol payload contains invalid field values.");
        }

        if (!validation.IsValid)
            throw new ArgumentException(validation.Issues[0].Message, nameof(request));

        var json = SerializeProtocol(request);
        EnsurePayloadWithinLimit(json);
        return json;
    }

    public static ExecutionerRequestEnvelope DeserializeRequest(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        EnsurePayloadWithinLimit(json);
        using var document = JsonDocument.Parse(json, CreateDocumentOptions());
        var root = document.RootElement;
        RejectDuplicateProperties(root);
        RequireProperties(root, "protocolVersion", "correlationId", "operation");
        if (root.GetProperty("operation").ValueKind == JsonValueKind.Object)
            RequireProperties(root.GetProperty("operation"),
                "commandName", "parameterSetName", "arguments");

        var request = DeserializeProtocol<ExecutionerRequestEnvelope>(json);

        var validation = ExecutionerProtocolValidator.Validate(request);
        if (!validation.IsValid)
            throw new JsonException(validation.Issues[0].Message);

        return request;
    }

    public static string SerializeResponse(ExecutionerResponseEnvelope response)
    {
        ArgumentNullException.ThrowIfNull(response);
        ValidateResponse(response);
        var json = SerializeProtocol(response);
        EnsurePayloadWithinLimit(json);
        return json;
    }

    public static ExecutionerResponseEnvelope DeserializeResponse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        EnsurePayloadWithinLimit(json);
        using var document = JsonDocument.Parse(json, CreateDocumentOptions());
        RejectDuplicateProperties(document.RootElement);
        RequireProperties(document.RootElement, "correlationId", "outcome");

        var response = DeserializeProtocol<ExecutionerResponseEnvelope>(json);
        ValidateResponse(response);
        return response;
    }

    private static string SerializeProtocol<T>(T payload)
    {
        try
        {
            return JsonSerializer.Serialize(payload, Options);
        }
        catch (JsonException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            InvalidOperationException or
            NotSupportedException or
            NullReferenceException)
        {
            // Invalid model state and unsupported values must not leak serializer
            // implementation exceptions across the protocol boundary.
            throw new JsonException("Protocol payload contains invalid field values.");
        }
    }

    private static T DeserializeProtocol<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options)
                ?? throw new JsonException("Protocol payload cannot be null.");
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            InvalidOperationException or
            NullReferenceException)
        {
            // Model constructors and mapping operations can reject malformed JSON,
            // including null required values and invalid nested model state, before
            // the protocol validator runs. Normalize only known
            // data-shape failures at the wire boundary; parser JsonExceptions pass through.
            throw new JsonException("Protocol payload contains invalid field values.", exception);
        }
    }

    private static void EnsurePayloadWithinLimit(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaximumPayloadBytes)
            throw new JsonException($"Protocol payload exceeds the {MaximumPayloadBytes}-byte limit.");
    }

    private static JsonDocumentOptions CreateDocumentOptions() => new()
    {
        MaxDepth = MaximumJsonDepth
    };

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
        if (!ExecutionerProtocolValidator.IsValidCorrelationId(response.CorrelationId))
            throw new JsonException("Response correlation ID is invalid.");

        if (!Enum.IsDefined(response.Outcome))
            throw new JsonException("Response outcome is invalid.");

        if (response.ErrorCode is not null &&
            (string.IsNullOrWhiteSpace(response.ErrorCode) ||
             response.ErrorCode.Length > MaximumErrorCodeLength ||
             response.ErrorCode.Any(character =>
                 !(character is >= 'a' and <= 'z' or
                   >= 'A' and <= 'Z' or
                   >= '0' and <= '9' or '_' or '-' or '.'))))
            throw new JsonException("Response error code is invalid.");

        if (response.Error is not null &&
            (string.IsNullOrWhiteSpace(response.Error) ||
             response.Error.Length > MaximumErrorMessageLength ||
             response.Error.Any(character => character is < ' ' or > '~')))
            throw new JsonException("Response error message must contain printable ASCII characters only.");

        if (response.Output is not null &&
            (response.Output.Length > MaximumOutputLength ||
             response.Output.Any(character =>
                 char.IsControl(character) && character is not ('\\r' or '\\n' or '\\t'))))
            throw new JsonException("Response output exceeds its safe content limits.");

        if (response.Outcome == ExecutionerOutcome.Succeeded &&
            (response.ErrorCode is not null || response.Error is not null))
            throw new JsonException("A successful response cannot contain an error.");

        if (response.Outcome != ExecutionerOutcome.Succeeded &&
            response.ErrorCode is null)
            throw new JsonException("A non-success response must contain a stable error code.");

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
            WriteIndented = false,
            MaxDepth = MaximumJsonDepth
        };
        options.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false));
        return options;
    }
}