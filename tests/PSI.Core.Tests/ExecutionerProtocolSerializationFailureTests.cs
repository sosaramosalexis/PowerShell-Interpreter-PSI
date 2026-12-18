using System.Text.Json;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ExecutionerProtocolSerializationFailureTests
{
    [Fact]
    public void RequestSerializationNormalizesUndefinedJsonArgument()
    {
        var operation = new ExecutionerOperation(
            "Get-Service",
            null,
            "Name",
            new Dictionary<string, JsonElement>());
        // Simulate corrupted in-memory model state after construction. The public
        // constructor correctly clones values and rejects Undefined JsonElements,
        // so inject one only to exercise the serializer's defensive boundary.
        typeof(ExecutionerOperation)
            .GetProperty(nameof(ExecutionerOperation.Arguments))!
            .SetValue(operation, new Dictionary<string, JsonElement>
            {
                ["Name"] = default
            });
        var request = new ExecutionerRequestEnvelope(1, "corr-serialize", operation);

        var exception = Assert.Throws<JsonException>(
            () => ExecutionerProtocolJson.SerializeRequest(request));

        Assert.Equal("Protocol payload contains invalid field values.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void RequestSerializationStillRejectsInvalidEnvelopeAtValidationBoundary()
    {
        var request = new ExecutionerRequestEnvelope(
            2,
            "corr-serialize",
            new ExecutionerOperation(
                "Get-Service",
                null,
                "Name",
                new Dictionary<string, JsonElement>()));

        var exception = Assert.Throws<ArgumentException>(
            () => ExecutionerProtocolJson.SerializeRequest(request));

        Assert.Contains("not supported", exception.Message);
    }

    [Fact]
    public void ResponseSerializationKeepsCanonicalValidPayloadCompatible()
    {
        var response = new ExecutionerResponseEnvelope(
            "corr-serialize",
            ExecutionerOutcome.Failed,
            ErrorCode: "operation_failed",
            Error: "Operation failed safely.");

        var json = ExecutionerProtocolJson.SerializeResponse(response);

        Assert.Equal(
            """{"correlationId":"corr-serialize","outcome":"failed","output":null,"errorCode":"operation_failed","error":"Operation failed safely."}""",
            json);
        Assert.Equal(response, ExecutionerProtocolJson.DeserializeResponse(json));
    }
}
