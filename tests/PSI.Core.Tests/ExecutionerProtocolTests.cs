using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ExecutionerProtocolTests
{
    private static ExecutionerOperation ValidOperation() =>
        new("Get-Service", "Microsoft.PowerShell.Management", "Name",
            new Dictionary<string, JsonElement>());

    [Fact]
    public void ValidEnvelopePassesAndProducesImmutableValidatedOperation()
    {
        var request = new ExecutionerRequestEnvelope(1, "corr-123", ValidOperation());

        var result = ExecutionerProtocolValidator.Validate(request);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Operation);
        Assert.Equal("Get-Service", result.Operation.CommandName);
        Assert.Equal("Name", result.Operation.ParameterSetName);
    }

    [Fact]
    public void UnsupportedProtocolVersionIsRejected()
    {
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(2, "corr-123", ValidOperation()));

        Assert.False(result.IsValid);
        Assert.Equal("UnsupportedProtocolVersion", Assert.Single(result.Issues).Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void EveryUnsupportedProtocolVersionUsesTheStableValidationCode(int version)
    {
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(version, "corr-version", ValidOperation()));

        Assert.False(result.IsValid);
        Assert.Null(result.Operation);
        Assert.Equal("UnsupportedProtocolVersion", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void CurrentProtocolVersionIsAcceptedAtValidationAndSerializationBoundaries()
    {
        var request = new ExecutionerRequestEnvelope(
            ExecutionerProtocolValidator.CurrentProtocolVersion,
            "corr-version-current",
            ValidOperation());

        Assert.True(ExecutionerProtocolValidator.Validate(request).IsValid);

        var json = ExecutionerProtocolJson.SerializeRequest(request);
        var restored = ExecutionerProtocolJson.DeserializeRequest(json);

        Assert.Equal(ExecutionerProtocolValidator.CurrentProtocolVersion, restored.ProtocolVersion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void RequestSerializationRejectsEveryUnsupportedProtocolVersion(int version)
    {
        var request = new ExecutionerRequestEnvelope(version, "corr-version", ValidOperation());

        Assert.Throws<ArgumentException>(() => ExecutionerProtocolJson.SerializeRequest(request));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(-2147483648)]
    [InlineData(2147483647)]
    public void RequestDeserializationRejectsEveryUnsupportedProtocolVersion(int version)
    {
        var json = "{\"protocolVersion\":" + version + ",\"correlationId\":\"corr-version\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("\"1\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("1.0")]
    [InlineData("1e0")]
    [InlineData("2147483648")]
    public void RequestDeserializationRejectsMalformedProtocolVersionRepresentations(string versionJson)
    {
        var json = "{\"protocolVersion\":" + versionJson + ",\"correlationId\":\"corr-version\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("\"protocolVersion2\"")]
    [InlineData("\"version\"")]
    [InlineData("\"minimumProtocolVersion\"")]
    public void RequestDeserializationRejectsUnrecognizedVersionSpecificFields(string propertyName)
    {
        var json = "{\"protocolVersion\":1," + propertyName + ":2,\"correlationId\":\"corr-version\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\ncorrelation")]
    public void InvalidCorrelationIdIsRejected(string correlationId)
    {
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, correlationId, ValidOperation()));

        Assert.False(result.IsValid);
        Assert.Equal("InvalidCorrelationId", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void OversizedCorrelationIdIsRejected()
    {
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, new string('x', 129), ValidOperation()));

        Assert.False(result.IsValid);
        Assert.Equal("InvalidCorrelationId", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void MissingOperationIsRejected()
    {
        var request = new ExecutionerRequestEnvelope(1, "corr-123", null!);

        var result = ExecutionerProtocolValidator.Validate(request);

        Assert.False(result.IsValid);
        Assert.Equal("OperationRequired", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void MissingCommandOrParameterSetIsRejected()
    {
        var missingCommand = new ExecutionerOperation("", null, "Name",
            new Dictionary<string, JsonElement>());
        var missingSet = new ExecutionerOperation("Get-Service", null, " ",
            new Dictionary<string, JsonElement>());

        Assert.Equal("CommandNameRequired",
            Assert.Single(ExecutionerProtocolValidator.Validate(
                new ExecutionerRequestEnvelope(1, "corr", missingCommand)).Issues).Code);
        Assert.Equal("ParameterSetRequired",
            Assert.Single(ExecutionerProtocolValidator.Validate(
                new ExecutionerRequestEnvelope(1, "corr", missingSet)).Issues).Code);
    }

    [Fact]
    public void FromValidatedOperationCopiesTheOperationWithoutChangingIt()
    {
        var validated = new ValidatedOperation(
            "Get-Service", null, "Name", new Dictionary<string, JsonElement>());
        var payload = ExecutionerOperation.FromValidatedOperation(validated);

        Assert.Equal(validated.CommandName, payload.CommandName);
        Assert.Equal(validated.ParameterSetName, payload.ParameterSetName);
        Assert.Empty(payload.Arguments);
    }

    [Fact]
    public void RequestDoesNotContainCallerOrTargetIdentityFields()
    {
        var propertyNames = typeof(ExecutionerRequestEnvelope)
            .GetProperties()
            .Select(property => property.Name);

        Assert.DoesNotContain("CallerId", propertyNames);
        Assert.DoesNotContain("Target", propertyNames);
        Assert.DoesNotContain("TenantId", propertyNames);
    }
    [Fact]
    public void RequestJsonRoundTripPreservesTypedArgumentsAndUsesCamelCase()
    {
        using var document = JsonDocument.Parse("""{"serviceName":"Spooler","enabled":true,"retryCount":3}""");
        var arguments = document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone());
        var operation = new ExecutionerOperation(
            "Get-Service", "Microsoft.PowerShell.Management", "Name", arguments);
        var request = new ExecutionerRequestEnvelope(1, "corr-json-1", operation);

        var json = ExecutionerProtocolJson.SerializeRequest(request);
        var restored = ExecutionerProtocolJson.DeserializeRequest(json);

        Assert.Contains("\"protocolVersion\"", json);
        Assert.Contains("\"correlationId\"", json);
        Assert.Equal(1, restored.ProtocolVersion);
        Assert.Equal("corr-json-1", restored.CorrelationId);
        Assert.Equal("Spooler", restored.Operation.Arguments["serviceName"].GetString());
        Assert.True(restored.Operation.Arguments["enabled"].GetBoolean());
        Assert.Equal(3, restored.Operation.Arguments["retryCount"].GetInt32());
    }

    [Fact]
    public void RequestSerializationRejectsInvalidEnvelope()
    {
        var request = new ExecutionerRequestEnvelope(99, "corr", ValidOperation());

        Assert.Throws<ArgumentException>(() => ExecutionerProtocolJson.SerializeRequest(request));
    }

    [Theory]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}},"callerId":"spoofed"}""")]
    [InlineData("""{"protocolVersion":2,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"bad\nvalue","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    public void RequestDeserializationRejectsUnknownOrInvalidEnvelope(string json)
    {
        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Fact]
    public void ResponseJsonRoundTripUsesStableSnakeCaseOutcome()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr-response", ExecutionerOutcome.AuthorizationDenied,
            ErrorCode: "authorization_denied", Error: "Operation was not permitted.");

        var json = ExecutionerProtocolJson.SerializeResponse(response);
        var restored = ExecutionerProtocolJson.DeserializeResponse(json);

        Assert.Contains("\"authorization_denied\"", json);
        Assert.Equal(response, restored);
    }

    [Fact]
    public void ResponseDeserializationRejectsUnknownOutcomeAndUnsafeOutputOnFailure()
    {
        const string unknownOutcome =
            """{"correlationId":"corr","outcome":"unknown_state","output":null,"errorCode":null,"error":null}""";
        const string failedWithOutput =
            """{"correlationId":"corr","outcome":"failed","output":"sensitive","errorCode":"failed","error":"failed"}""";

        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(unknownOutcome));
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(failedWithOutput));
    }

    [Fact]
    public void SuccessfulResponseCannotContainErrorFields()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Succeeded, ErrorCode: "unexpected");

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(response));
    }


    [Fact]
    public void RequestJsonRoundTripPreservesAllJsonValueKinds()
    {
        const string fixture = """{"protocolVersion":1,"correlationId":"corr-values","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{"text":"hello","enabled":true,"count":42,"nothing":null,"items":[1,"two"],"metadata":{"source":"fixture"}}}}""";

        var request = ExecutionerProtocolJson.DeserializeRequest(fixture);
        var arguments = request.Operation.Arguments;

        Assert.Equal("hello", arguments["text"].GetString());
        Assert.True(arguments["enabled"].GetBoolean());
        Assert.Equal(42, arguments["count"].GetInt32());
        Assert.Equal(JsonValueKind.Null, arguments["nothing"].ValueKind);
        Assert.Equal(JsonValueKind.Array, arguments["items"].ValueKind);
        Assert.Equal(JsonValueKind.Object, arguments["metadata"].ValueKind);

        using var original = JsonDocument.Parse(fixture);
        using var serialized = JsonDocument.Parse(
            ExecutionerProtocolJson.SerializeRequest(request));
        Assert.Equal(original.RootElement.GetProperty("operation").GetProperty("arguments").GetRawText(),
            serialized.RootElement.GetProperty("operation").GetProperty("arguments").GetRawText());
    }

    [Theory]
    [InlineData("""{"outcome":"failed"}""")]
    [InlineData("""{"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name"}}""")]
    public void JsonDeserializationRejectsMissingRequiredFields(string json)
    {
        Assert.Throws<JsonException>(() =>
        {
            if (json.Contains("outcome"))
                ExecutionerProtocolJson.DeserializeResponse(json);
            else
                ExecutionerProtocolJson.DeserializeRequest(json);
        });
    }

    [Theory]
    [InlineData(ExecutionerOutcome.Succeeded, "succeeded")]
    [InlineData(ExecutionerOutcome.AuthorizationDenied, "authorization_denied")]
    [InlineData(ExecutionerOutcome.SubmissionRejected, "submission_rejected")]
    [InlineData(ExecutionerOutcome.Failed, "failed")]
    public void EveryResponseOutcomeUsesItsStableWireName(
        ExecutionerOutcome outcome, string wireName)
    {
        var response = new ExecutionerResponseEnvelope(
            "corr-enum", outcome,
            ErrorCode: outcome == ExecutionerOutcome.Succeeded ? null : "safe_error",
            Error: outcome == ExecutionerOutcome.Succeeded ? null : "Safe error.");

        var json = ExecutionerProtocolJson.SerializeResponse(response);
        Assert.Contains($"\"outcome\":\"{wireName}\"", json);
        Assert.Equal(outcome, ExecutionerProtocolJson.DeserializeResponse(json).Outcome);
    }

    [Fact]
    public void ResponseJsonRejectsNumericEnumValues()
    {
        const string json = """{"correlationId":"corr","outcome":0}""";
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void JsonDeserializationRejectsCaseChangedPropertyNames()
    {
        const string json = """{"ProtocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""";
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("""{"protocolVersion":1,"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{"filter":"one","filter":"two"}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{"nested":{"key":1,"key":2}}}}""")]
    public void RequestDeserializationRejectsDuplicatePropertiesAtEveryDepth(string json)
    {
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Fact]
    public void ProtocolOperationNamesAcceptTheMaximumLengthAndRejectLongerValues()
    {
        var validName = new string('x', ExecutionerProtocolValidator.MaximumOperationNameLength);
        var valid = new ExecutionerRequestEnvelope(1, "corr", new ExecutionerOperation(
            validName, validName, validName, new Dictionary<string, JsonElement>
            {
                [validName] = JsonDocument.Parse("1").RootElement.Clone()
            }));
        Assert.True(ExecutionerProtocolValidator.Validate(valid).IsValid);

        var invalid = new ExecutionerRequestEnvelope(1, "corr", new ExecutionerOperation(
            validName + "x", null, "Name", new Dictionary<string, JsonElement>()));
        Assert.Equal("CommandNameInvalid",
            Assert.Single(ExecutionerProtocolValidator.Validate(invalid).Issues).Code);
    }

    [Fact]
    public void ProtocolRejectsMoreThanMaximumArgumentCount()
    {
        using var document = JsonDocument.Parse("0");
        var arguments = Enumerable.Range(0, ExecutionerProtocolValidator.MaximumArgumentCount + 1)
            .ToDictionary(index => $"arg{index}", _ => document.RootElement.Clone());
        var request = new ExecutionerRequestEnvelope(1, "corr",
            new ExecutionerOperation("Get-Service", null, "Name", arguments));

        Assert.Equal("TooManyArguments",
            Assert.Single(ExecutionerProtocolValidator.Validate(request).Issues).Code);
    }

    [Fact]
    public void ResponseErrorMetadataEnforcesDocumentedFieldLimits()
    {
        var valid = new ExecutionerResponseEnvelope("corr", ExecutionerOutcome.Failed,
            ErrorCode: new string('c', ExecutionerProtocolJson.MaximumErrorCodeLength),
            Error: new string('e', ExecutionerProtocolJson.MaximumErrorMessageLength));
        Assert.NotEmpty(ExecutionerProtocolJson.SerializeResponse(valid));

        var invalidCode = valid with
        {
            ErrorCode = new string('c', ExecutionerProtocolJson.MaximumErrorCodeLength + 1)
        };
        var invalidMessage = valid with
        {
            Error = new string('e', ExecutionerProtocolJson.MaximumErrorMessageLength + 1)
        };

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(invalidCode));
        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(invalidMessage));
    }

    [Fact]
    public void ResponseDeserializationRejectsOversizedErrorMetadata()
    {
        var error = new string('e', ExecutionerProtocolJson.MaximumErrorMessageLength + 1);
        var json = JsonSerializer.Serialize(new
        {
            correlationId = "corr",
            outcome = "failed",
            errorCode = "failed",
            error
        });

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void NonSuccessResponseRequiresErrorCodeWhenSerializing()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Failed, Error: "Operation failed.");

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(response));
    }

    [Fact]
    public void NonSuccessResponseRequiresErrorCodeWhenDeserializing()
    {
        const string json = """{"correlationId":"corr","outcome":"failed","error":"Operation failed."}""";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Theory]
    [InlineData("error code")]
    [InlineData("error/code")]
    [InlineData("error:code")]
    [InlineData("bad\\ncode")]
    [InlineData("código")]
    public void ResponseRejectsErrorCodesOutsideMachineReadableCharacterSet(string errorCode)
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Failed, ErrorCode: errorCode);

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(response));
    }

    [Fact]
    public void ResponseAcceptsMaximumLengthMachineReadableErrorCode()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Failed,
            ErrorCode: new string('a', ExecutionerProtocolJson.MaximumErrorCodeLength));

        var json = ExecutionerProtocolJson.SerializeResponse(response);
        Assert.Equal(response, ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void ResponseDeserializationRejectsInvalidMachineReadableErrorCode()
    {
        const string json = """{"correlationId":"corr","outcome":"failed","errorCode":"bad/code"}""";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void ResponseDeserializationRejectsDuplicateProperties()
    {
        const string json = """{"correlationId":"corr","outcome":"failed","outcome":"succeeded"}""";

        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void RequestDeserializationRejectsPayloadLargerThanOneMiB()
    {
        var json = "{\"padding\":\"" + new string('x', ExecutionerProtocolJson.MaximumPayloadBytes) + "\"}";
        Assert.ThrowsAny<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Fact]
    public void ResponseDeserializationRejectsPayloadLargerThanOneMiB()
    {
        var json = "{\"padding\":\"" + new string('x', ExecutionerProtocolJson.MaximumPayloadBytes) + "\"}";
        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void RequestDeserializationRejectsJsonNestedBeyondMaximumDepth()
    {
        var nested = new string('[', ExecutionerProtocolJson.MaximumJsonDepth + 1) +
            "0" + new string(']', ExecutionerProtocolJson.MaximumJsonDepth + 1);
        var json = "{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{\"nested\":" +
            nested + "}}}";
        Assert.ThrowsAny<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Fact]
    public void ResponseSerializationRejectsOversizedOutput()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Succeeded,
            Output: new string('x', ExecutionerProtocolJson.MaximumPayloadBytes));
        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(response));
    }

    [Theory]
    [InlineData("bad\nname")]
    [InlineData("bad\tname")]
    [InlineData("   ")]
    public void ProtocolRejectsArgumentNamesThatAreNotPrintable(string argumentName)
    {
        using var value = JsonDocument.Parse("1");
        var operation = new ExecutionerOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement> { [argumentName] = value.RootElement.Clone() });
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, "corr", operation));

        Assert.False(result.IsValid);
        Assert.Equal("InvalidArgumentName", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void ProtocolRejectsArgumentNamesThatDifferOnlyByCase()
    {
        using var value = JsonDocument.Parse("1");
        var operation = new ExecutionerOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement>
            {
                ["Name"] = value.RootElement.Clone(),
                ["name"] = value.RootElement.Clone()
            });

        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, "corr", operation));

        Assert.False(result.IsValid);
        Assert.Equal("DuplicateArgumentName", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void RequestDeserializationRejectsCaseInsensitiveArgumentNameCollision()
    {
        const string json = """{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{"Name":"one","name":"two"}}}""";

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Fact]
    public void RequestSerializationRejectsCaseInsensitiveArgumentNameCollision()
    {
        using var value = JsonDocument.Parse("1");
        var operation = new ExecutionerOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement>
            {
                ["Name"] = value.RootElement.Clone(),
                ["name"] = value.RootElement.Clone()
            });
        var request = new ExecutionerRequestEnvelope(1, "corr", operation);

        Assert.Throws<ArgumentException>(() => ExecutionerProtocolJson.SerializeRequest(request));
    }

    [Theory]
    [InlineData("line\nbreak")]
    [InlineData("tab\tcharacter")]
    [InlineData("delete\u007f")]
    [InlineData("non-ascii café")]
    [InlineData("emoji 😀")]
    [InlineData("   ")]
    public void ResponseRejectsNonPrintableAsciiErrorMessagesOnWriteAndRead(string error)
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Failed, ErrorCode: "failed", Error: error);

        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.SerializeResponse(response));

        var json = JsonSerializer.Serialize(new
        {
            correlationId = "corr",
            outcome = "failed",
            errorCode = "failed",
            error
        });
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Fact]
    public void ResponseAcceptsPrintableAsciiErrorMessageAtExactMaximumLength()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr", ExecutionerOutcome.Failed,
            ErrorCode: "failed",
            Error: new string('!', ExecutionerProtocolJson.MaximumErrorMessageLength));

        var json = ExecutionerProtocolJson.SerializeResponse(response);
        Assert.Equal(response, ExecutionerProtocolJson.DeserializeResponse(json));
    }


    [Theory]
    [InlineData(" corr")]
    [InlineData("corr ")]
    [InlineData("corr id")]
    [InlineData("café")]
    [InlineData("corr\u007f")]
    public void CorrelationIdRejectsWhitespaceAndNonVisibleAscii(string correlationId)
    {
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, correlationId, ValidOperation()));

        Assert.False(result.IsValid);
        Assert.Equal("InvalidCorrelationId", Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void CorrelationIdAcceptsVisibleAsciiBoundary()
    {
        var maximum = new string('~', ExecutionerProtocolValidator.MaximumCorrelationIdLength);
        var result = ExecutionerProtocolValidator.Validate(
            new ExecutionerRequestEnvelope(1, maximum, ValidOperation()));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(" corr")]
    [InlineData("corr id")]
    [InlineData("café")]
    [InlineData("corr\u007f")]
    public void ResponseSerializationRejectsInvalidCorrelationIds(string correlationId)
    {
        var response = new ExecutionerResponseEnvelope(
            correlationId, ExecutionerOutcome.Succeeded);

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.SerializeResponse(response));
    }

    [Theory]
    [InlineData("corr id")]
    [InlineData("corr\u007f")]
    [InlineData("café")]
    public void ResponseDeserializationRejectsInvalidCorrelationId(string correlationId)
    {
        var json = JsonSerializer.Serialize(new
        {
            correlationId,
            outcome = "succeeded"
        });

        Assert.Throws<JsonException>(() => ExecutionerProtocolJson.DeserializeResponse(json));
    }


    [Fact]
    public void RequestRoundTripPreservesBoundaryLengthIdentifiersAndNestedTypedValues()
    {
        var boundaryName = new string('x', ExecutionerProtocolValidator.MaximumOperationNameLength);
        var boundaryArgumentName = new string('a', ExecutionerProtocolValidator.MaximumOperationNameLength);
        var boundaryCorrelation = new string('c', ExecutionerProtocolValidator.MaximumCorrelationIdLength);
        using var values = JsonDocument.Parse(
            """{"empty":"","zero":0,"negative":-9223372036854775808,"decimal":1.25,"truth":false,"nothing":null,"array":[null,true,{"nested":"value"}]}""");
        var arguments = values.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone());
        arguments[boundaryArgumentName] = JsonDocument.Parse("\"boundary\"").RootElement.Clone();

        var request = new ExecutionerRequestEnvelope(1, boundaryCorrelation,
            new ExecutionerOperation(boundaryName, boundaryName, boundaryName, arguments));

        var json = ExecutionerProtocolJson.SerializeRequest(request);
        var restored = ExecutionerProtocolJson.DeserializeRequest(json);

        Assert.Equal(request.ProtocolVersion, restored.ProtocolVersion);
        Assert.Equal(boundaryCorrelation, restored.CorrelationId);
        Assert.Equal(boundaryName, restored.Operation.CommandName);
        Assert.Equal(boundaryName, restored.Operation.ModuleName);
        Assert.Equal(boundaryName, restored.Operation.ParameterSetName);
        Assert.Equal(JsonValueKind.Array, restored.Operation.Arguments["array"].ValueKind);
        Assert.Equal(JsonValueKind.Object,
            restored.Operation.Arguments["array"][2].ValueKind);
        Assert.Equal(long.MinValue, restored.Operation.Arguments["negative"].GetInt64());
        Assert.Equal(1.25, restored.Operation.Arguments["decimal"].GetDouble());
        Assert.Equal("boundary", restored.Operation.Arguments[boundaryArgumentName].GetString());
    }

    [Theory]
    [InlineData(ExecutionerOutcome.Succeeded)]
    [InlineData(ExecutionerOutcome.AuthorizationDenied)]
    [InlineData(ExecutionerOutcome.SubmissionRejected)]
    [InlineData(ExecutionerOutcome.Failed)]
    public void ResponseRoundTripPreservesAllStableFieldsAndBoundaryValues(ExecutionerOutcome outcome)
    {
        var response = new ExecutionerResponseEnvelope(
            new string('r', ExecutionerProtocolValidator.MaximumCorrelationIdLength),
            outcome,
            Output: outcome == ExecutionerOutcome.Succeeded
                ? new string('o', ExecutionerProtocolJson.MaximumOutputLength)
                : null,
            ErrorCode: outcome == ExecutionerOutcome.Succeeded
                ? null
                : new string('e', ExecutionerProtocolJson.MaximumErrorCodeLength),
            Error: outcome == ExecutionerOutcome.Succeeded
                ? null
                : new string('!', ExecutionerProtocolJson.MaximumErrorMessageLength));

        var json = ExecutionerProtocolJson.SerializeResponse(response);
        var restored = ExecutionerProtocolJson.DeserializeResponse(json);

        Assert.Equal(response, restored);
        Assert.Contains($"\"outcome\":\"{outcome switch
        {
            ExecutionerOutcome.Succeeded => "succeeded",
            ExecutionerOutcome.AuthorizationDenied => "authorization_denied",
            ExecutionerOutcome.SubmissionRejected => "submission_rejected",
            ExecutionerOutcome.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(outcome))
        }}\"", json);
    }

    [Theory]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}},"extra":true}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}},"protocolversion":1}""")]
    [InlineData("""{"correlationId":"corr","outcome":"succeeded","extra":true}""")]
    [InlineData("""{"correlationId":"corr","outcome":"succeeded","output":"ok","Output":"shadow"}""")]
    public void RoundTripBoundaryContinuesRejectingUnknownAndNonCanonicalFields(string json)
    {
        Assert.Throws<JsonException>(() =>
        {
            if (json.Contains("\"protocolVersion\""))
                ExecutionerProtocolJson.DeserializeRequest(json);
            else
                ExecutionerProtocolJson.DeserializeResponse(json);
        });
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData("\"request\"")]
    public void RequestDeserializationRejectsUnexpectedRootTokenKinds(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":[],}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":[]}}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":null}}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":[],\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}")]
    public void RequestDeserializationRejectsUnexpectedFieldTokenKinds(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("{\"protocolVersion\":1,\"\\u0070rotocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{\"filter\":1,\"\\u0066ilter\":2}}}")]
    public void RequestDeserializationRejectsEscapedDuplicatePropertyNames(string json)
    {
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("{\"ProtocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"CommandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{\"Name\":1,\"name\":2}}}")]
    public void RequestDeserializationRejectsCaseVariantProtocolProperties(string json)
    {
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}} {}")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}} true")]
    [InlineData("{\"protocolVersion\":1,\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}} garbage")]
    public void RequestDeserializationRejectsTrailingJsonContent(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }

    [Theory]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":\"succeeded\"} {}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":\"succeeded\"} false")]
    public void ResponseDeserializationRejectsTrailingJsonContent(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("false")]
    [InlineData("0")]
    public void ResponseDeserializationRejectsUnexpectedRootTokenKinds(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Theory]
    [InlineData("{\"correlationId\":[],\"outcome\":\"succeeded\"}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":[]}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":true}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":null}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":\"succeeded\",\"output\":{}}")]
    public void ResponseDeserializationRejectsUnexpectedFieldTokenKinds(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Theory]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":\"succeeded\",\"\\u006futcome\":\"failed\"}")]
    [InlineData("{\"correlationId\":\"corr\",\"outcome\":\"succeeded\",\"Output\":\"shadow\"}")]
    [InlineData("{\"CorrelationId\":\"corr\",\"outcome\":\"succeeded\"}")]
    public void ResponseDeserializationRejectsEscapedDuplicatesAndCaseVariants(string json)
    {
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }

    [Theory]
    [InlineData("1.0")]
    [InlineData("1e0")]
    [InlineData("\"1\"")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("2147483648")]
    [InlineData("-2147483649")]
    public void RequestDeserializationRejectsNonCanonicalOrOutOfRangeVersionNumbers(string version)
    {
        var json = "{\"protocolVersion\":" + version +
            ",\"correlationId\":\"corr\",\"operation\":{\"commandName\":\"Get-Service\",\"moduleName\":null,\"parameterSetName\":\"Name\",\"arguments\":{}}}";
        Assert.ThrowsAny<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));
    }


    [Theory]
    [InlineData("""{"protocolVersion":1,"correlationId":null,"operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":null,"moduleName":null,"parameterSetName":"Name","arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":null,"arguments":{}}}""")]
    [InlineData("""{"protocolVersion":1,"correlationId":"corr","operation":{"commandName":"Get-Service","moduleName":null,"parameterSetName":"Name","arguments":null}}""")]
    public void RequestDeserializationNormalizesNullRequiredAndNestedValues(string json)
    {
        var exception = Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeRequest(json));

        Assert.Equal("Protocol payload contains invalid field values.",
            exception.Message);
    }

    [Theory]
    [InlineData("""{"correlationId":null,"outcome":"succeeded"}""")]
    [InlineData("""{"correlationId":"corr","outcome":"failed","errorCode":null}""")]
    [InlineData("""{"correlationId":"corr","outcome":"failed","errorCode":{},"error":"failed"}""")]
    [InlineData("""{"correlationId":"corr","outcome":"failed","errorCode":"failed","error":{}}""")]
    public void ResponseDeserializationNormalizesNullAndMalformedMetadata(string json)
    {
        Assert.Throws<JsonException>(() =>
            ExecutionerProtocolJson.DeserializeResponse(json));
    }


}
