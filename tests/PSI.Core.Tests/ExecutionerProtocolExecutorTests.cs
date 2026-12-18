using System.Text.Json;
using System.Reflection;
using PSI.Core;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ExecutionerProtocolExecutorTests
{
    private sealed class StubTransport(Func<string, CancellationToken, Task<string>> exchange)
        : IExecutionerTransport
    {
        public string? RequestJson { get; private set; }

        public Task<string> ExchangeAsync(string requestJson, CancellationToken cancellationToken)
        {
            RequestJson = requestJson;
            return exchange(requestJson, cancellationToken);
        }
    }

    private static ValidatedOperation Operation()
    {
        using var document = JsonDocument.Parse("""{"serviceName":"Spooler","enabled":true}""");
        var arguments = document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.Clone());
        return new ValidatedOperation("Get-Service", "Microsoft.PowerShell.Management", "Name", arguments);
    }

    [Fact]
    public async Task SendsVersionedRequestAndMapsSuccessfulResponse()
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "corr-test", ExecutionerOutcome.Succeeded, Output: "Spooler"))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal("Spooler", result.Output);
        var sent = ExecutionerProtocolJson.DeserializeRequest(transport.RequestJson!);
        Assert.Equal(1, sent.ProtocolVersion);
        Assert.Equal("corr-test", sent.CorrelationId);
        Assert.Equal("Get-Service", sent.Operation.CommandName);
        Assert.True(sent.Operation.Arguments["enabled"].GetBoolean());
        Assert.Equal(
            """{"protocolVersion":1,"correlationId":"corr-test","operation":{"commandName":"Get-Service","moduleName":"Microsoft.PowerShell.Management","parameterSetName":"Name","arguments":{"serviceName":"Spooler","enabled":true}}}""",
            transport.RequestJson);
    }

    [Theory]
    [InlineData(ExecutionerOutcome.AuthorizationDenied, ExecutionStatus.AuthorizationDenied,
        "authorization_denied", "The operation is not authorized.")]
    [InlineData(ExecutionerOutcome.SubmissionRejected, ExecutionStatus.SubmissionRejected,
        "submission_already_used", "This operation instance has already been submitted.")]
    [InlineData(ExecutionerOutcome.Failed, ExecutionStatus.Failed,
        "execution_failed", "Execution failed.")]
    public async Task MapsNonSuccessOutcomesWithoutExposingRemoteDiagnostics(
        ExecutionerOutcome outcome,
        ExecutionStatus expectedStatus,
        string expectedErrorCode,
        string expectedError)
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "corr-test", outcome,
                ErrorCode: "remote_internal_detail",
                Error: "Remote stack or infrastructure detail."))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(expectedErrorCode, result.ErrorCode);
        Assert.Equal(expectedError, result.Error);
        Assert.Null(result.Output);
        Assert.DoesNotContain("Remote", result.Error ?? string.Empty);
        Assert.DoesNotContain("remote_internal_detail", result.ErrorCode ?? string.Empty);
    }

    [Fact]
    public async Task MapsSuccessfulResponseWithoutOutput()
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "corr-test", ExecutionerOutcome.Succeeded))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Succeeded, result.Status);
        Assert.True(result.Succeeded);
        Assert.Null(result.Output);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task RejectsResponseWithMismatchedCorrelationId()
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "different-correlation", ExecutionerOutcome.Succeeded, Output: "unexpected"))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Null(result.Output);
        Assert.Equal("correlation_mismatch", result.ErrorCode);
    }

    [Fact]
    public async Task InvalidResponseFailsClosed()
    {
        var transport = new StubTransport((_, _) => Task.FromResult("{not-json"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Null(result.Output);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \t\r\n")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"response\"")]
    [InlineData("42")]
    public async Task MalformedResponseContentFailsClosedWithoutExposingParserDetails(string responseJson)
    {
        var transport = new StubTransport((_, _) => Task.FromResult(responseJson));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Null(result.Output);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.NotNull(transport.RequestJson);
        Assert.DoesNotContain("JsonException", result.Error ?? string.Empty);
        Assert.DoesNotContain("JsonReader", result.Error ?? string.Empty);
    }

    [Fact]
    public async Task NullResponseContentFailsClosedWithoutExposingArgumentDiagnostics()
    {
        var transport = new StubTransport((_, _) => Task.FromResult<string>(null!));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Null(result.Output);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.NotNull(transport.RequestJson);
        Assert.DoesNotContain("ArgumentNullException", result.Error ?? string.Empty);
    }

    [Fact]
    public async Task TransportFailureIsNormalized()
    {
        var transport = new StubTransport((_, _) =>
            throw new InvalidOperationException("Sensitive endpoint detail."));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.DoesNotContain("Sensitive", result.Error ?? string.Empty);
    }

    [Fact]
    public async Task AsynchronousTransportFailureIsNormalizedWithoutDiagnostics()
    {
        var transport = new StubTransport((_, _) =>
            Task.FromException<string>(new InvalidOperationException("Async secret endpoint detail.")));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("execution_failed", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.DoesNotContain("Async secret", result.Error ?? string.Empty);
    }

    [Fact]
    public async Task UnrelatedTransportCancellationIsNormalizedAsFailure()
    {
        var transport = new StubTransport((_, _) =>
            Task.FromException<string>(new OperationCanceledException("Transport-local cancellation detail.")));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("execution_failed", result.ErrorCode);
        Assert.DoesNotContain("Transport-local", result.Error ?? string.Empty);
    }

    [Fact]
    public async Task CallerCancellationWinsWhenTransportReturnsSuccessfulResponse()
    {
        using var cancellation = new CancellationTokenSource();
        var response = ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
            "corr-test", ExecutionerOutcome.Succeeded, Output: "must-not-be-returned"));
        var transport = new StubTransport((_, _) =>
        {
            cancellation.Cancel();
            return Task.FromResult(response);
        });
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(Operation(), cancellation.Token));
    }

    [Fact]
    public async Task CallerCancellationWinsWhenTransportFaultsAtSameTime()
    {
        using var cancellation = new CancellationTokenSource();
        var transport = new StubTransport((_, _) =>
        {
            cancellation.Cancel();
            return Task.FromException<string>(new InvalidOperationException("Concurrent transport failure detail."));
        });
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(Operation(), cancellation.Token));
    }

    [Fact]
    public async Task CancellationIsForwardedAndPropagated()
    {
        using var cancellation = new CancellationTokenSource();
        var transport = new StubTransport((_, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            cancellation.Cancel();
            return Task.FromCanceled<string>(token);
        });
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(Operation(), cancellation.Token));
    }

    [Fact]
    public async Task ThrowingCorrelationIdFactoryFailsClosedWithoutExposingDiagnostics()
    {
        var transport = new StubTransport((_, _) =>
            Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => throw new InvalidOperationException("Sensitive correlation factory detail."));

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.DoesNotContain("Sensitive", result.Error ?? string.Empty);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task UnrelatedCorrelationFactoryCancellationFailsClosed()
    {
        var transport = new StubTransport((_, _) =>
            Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => throw new OperationCanceledException("Factory-local cancellation detail."));

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task CallerCancellationWinsWhenCorrelationFactoryFails()
    {
        using var cancellation = new CancellationTokenSource();
        var transport = new StubTransport((_, _) =>
            Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () =>
        {
            cancellation.Cancel();
            throw new InvalidOperationException("Concurrent factory failure detail.");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(Operation(), cancellation.Token));

        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task InvalidCorrelationIdNeverReachesTransport()
    {
        var transport = new StubTransport((_, _) =>
            Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "bad\ncorrelation");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task CorrelationIdWithWhitespaceOrNonAsciiNeverReachesTransport()
    {
        var transport = new StubTransport((_, _) => Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr id");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }


    [Fact]
    public async Task OutboundRequestPreservesValidatedSnapshotAndAllJsonValueKinds()
    {
        using var sourceDocument = JsonDocument.Parse(
            """{"text":"original","enabled":true,"count":42,"nothing":null,"items":[1,"two"],"metadata":{"source":"fixture"}}""");
        var sourceArguments = sourceDocument.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value);
        var operation = new ValidatedOperation(
            "Get-Service", "Microsoft.PowerShell.Management", "Name", sourceArguments);

        // Mutating the caller's source after validation must not alter the outbound snapshot.
        sourceArguments.Clear();
        using var replacement = JsonDocument.Parse("\"mutated\"");
        sourceArguments["text"] = replacement.RootElement;

        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "corr-integrity", ExecutionerOutcome.Succeeded, Output: "ok"))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-integrity");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.True(result.Succeeded);
        using var sentDocument = JsonDocument.Parse(transport.RequestJson!);
        var root = sentDocument.RootElement;
        Assert.Equal(1, root.GetProperty("protocolVersion").GetInt32());
        Assert.Equal("corr-integrity", root.GetProperty("correlationId").GetString());

        var rootProperties = root.EnumerateObject().Select(property => property.Name).ToArray();
        Assert.Equal(new[] { "protocolVersion", "correlationId", "operation" }, rootProperties);

        var sentOperation = root.GetProperty("operation");
        Assert.Equal("Get-Service", sentOperation.GetProperty("commandName").GetString());
        Assert.Equal("Microsoft.PowerShell.Management", sentOperation.GetProperty("moduleName").GetString());
        Assert.Equal("Name", sentOperation.GetProperty("parameterSetName").GetString());

        var operationProperties = sentOperation.EnumerateObject()
            .Select(property => property.Name).ToArray();
        Assert.Equal(new[] { "commandName", "moduleName", "parameterSetName", "arguments" }, operationProperties);

        var arguments = sentOperation.GetProperty("arguments");
        Assert.Equal("original", arguments.GetProperty("text").GetString());
        Assert.True(arguments.GetProperty("enabled").GetBoolean());
        Assert.Equal(42, arguments.GetProperty("count").GetInt32());
        Assert.Equal(JsonValueKind.Null, arguments.GetProperty("nothing").ValueKind);
        Assert.Equal("[1,\"two\"]", arguments.GetProperty("items").GetRawText());
        Assert.Equal("{\"source\":\"fixture\"}", arguments.GetProperty("metadata").GetRawText());
        Assert.DoesNotContain("callerId", transport.RequestJson!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tenantId", transport.RequestJson!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("target", transport.RequestJson!, StringComparison.OrdinalIgnoreCase);
    }


    [Fact]
    public async Task InvalidOutboundOperationMetadataNeverReachesTransport()
    {
        var invalidOperations = new[]
        {
            new ValidatedOperation(" ", null, "Name", new Dictionary<string, JsonElement>()),
            new ValidatedOperation("Get-Service", "bad\nmodule", "Name", new Dictionary<string, JsonElement>()),
            new ValidatedOperation("Get-Service", null,
                new string('x', ExecutionerProtocolValidator.MaximumOperationNameLength + 1),
                new Dictionary<string, JsonElement>())
        };

        foreach (var operation in invalidOperations)
        {
            var transport = new StubTransport((_, _) => Task.FromResult("{}"));
            var executor = new ExecutionerProtocolExecutor(transport, () => "corr-outbound");

            var result = await executor.ExecuteAsync(operation, CancellationToken.None);

            Assert.Equal(ExecutionStatus.Failed, result.Status);
            Assert.Equal("invalid_executioner_request", result.ErrorCode);
            Assert.Null(transport.RequestJson);
        }
    }

    [Fact]
    public async Task InvalidOutboundArgumentNameNeverReachesTransport()
    {
        using var value = JsonDocument.Parse("1");
        var operation = new ValidatedOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement> { ["bad\tname"] = value.RootElement });
        var transport = new StubTransport((_, _) => Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-outbound");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task TooManyOutboundArgumentsNeverReachTransport()
    {
        using var value = JsonDocument.Parse("0");
        var arguments = Enumerable.Range(0, ExecutionerProtocolValidator.MaximumArgumentCount + 1)
            .ToDictionary(index => $"arg{index}", _ => value.RootElement.Clone());
        var operation = new ValidatedOperation("Get-Service", null, "Name", arguments);
        var transport = new StubTransport((_, _) => Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-outbound");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task OversizedOutboundPayloadNeverReachesTransport()
    {
        using var value = JsonDocument.Parse(JsonSerializer.Serialize(
            new string('x', ExecutionerProtocolJson.MaximumPayloadBytes)));
        var operation = new ValidatedOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement> { ["payload"] = value.RootElement });
        var transport = new StubTransport((_, _) => Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-outbound");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Fact]
    public async Task ExcessivelyNestedOutboundArgumentNeverReachesTransport()
    {
        var nested = new string('[', ExecutionerProtocolJson.MaximumJsonDepth + 1) +
            "0" + new string(']', ExecutionerProtocolJson.MaximumJsonDepth + 1);
        using var value = JsonDocument.Parse(nested);
        var operation = new ValidatedOperation("Get-Service", null, "Name",
            new Dictionary<string, JsonElement> { ["nested"] = value.RootElement });
        var transport = new StubTransport((_, _) => Task.FromResult("{}"));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-outbound");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Null(transport.RequestJson);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"correlationId":"corr-response","outcome":"unknown_state"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"succeeded","errorCode":"unexpected"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"succeeded","error":"not allowed"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"authorization_denied","output":"not allowed","errorCode":"denied"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"submission_rejected","output":"not allowed","errorCode":"rejected"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"failed","output":"not allowed","errorCode":"failed"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"failed","error":"missing required code"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"failed"}""")]
    [InlineData("""{"correlationId":"corr-response","correlationId":"corr-response","outcome":"succeeded"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"succeeded","unexpected":"field"}""")]
    [InlineData("""{"correlationId":"corr-response","outcome":"succeeded","output":"bad\u001b[31mtext"}""")]
    public async Task InvalidInboundResponseNeverBecomesExecutionResult(string responseJson)
    {
        var transport = new StubTransport((_, _) => Task.FromResult(responseJson));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-response");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
        Assert.NotNull(transport.RequestJson);
    }

    [Fact]
    public async Task OversizedInboundResponseNeverBecomesExecutionResult()
    {
        var output = new string('x', ExecutionerProtocolJson.MaximumPayloadBytes);
        var responseJson = JsonSerializer.Serialize(new ExecutionerResponseEnvelope(
            "corr-response", ExecutionerOutcome.Succeeded, Output: output));
        var transport = new StubTransport((_, _) => Task.FromResult(responseJson));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-response");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
        Assert.NotNull(transport.RequestJson);
    }

    [Fact]
    public async Task ExcessivelyNestedInboundResponseNeverBecomesExecutionResult()
    {
        var nested = new string('[', ExecutionerProtocolJson.MaximumJsonDepth + 1) +
            "0" + new string(']', ExecutionerProtocolJson.MaximumJsonDepth + 1);
        var responseJson = """{"correlationId":"corr-response","outcome":"succeeded","output":""" +
            nested + "}";
        var transport = new StubTransport((_, _) => Task.FromResult(responseJson));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-response");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_response", result.ErrorCode);
        Assert.NotNull(transport.RequestJson);
    }

    [Fact]
    public async Task ValidInboundResponsePreservesNormalMultilineOutput()
    {
        const string output = "Name  Status\r\nSpooler Running\n";
        var responseJson = ExecutionerProtocolJson.SerializeResponse(
            new ExecutionerResponseEnvelope("corr-response", ExecutionerOutcome.Succeeded, Output: output));
        var transport = new StubTransport((_, _) => Task.FromResult(responseJson));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-response");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Equal(output, result.Output);
    }
    [Fact]
    public async Task CorruptedOutboundJsonValueFailsClosedWithoutInvokingTransport()
    {
        var operation = Operation();
        // Simulate corrupted validated state after its immutable snapshot was created.
        // This forces the adapter's outbound protocol preparation/serialization boundary
        // to reject an undefined JsonElement without exposing implementation details.
        typeof(ValidatedOperation)
            .GetField("<Arguments>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(operation, new Dictionary<string, JsonElement>
            {
                ["Name"] = default
            });

        var transport = new StubTransport((_, _) =>
            throw new InvalidOperationException("Transport must not be invoked."));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-corrupted");

        var result = await executor.ExecuteAsync(operation, CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("invalid_executioner_request", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.DoesNotContain("JsonElement", result.Error ?? string.Empty);
        Assert.DoesNotContain("Transport must not be invoked", result.Error ?? string.Empty);
        Assert.Null(transport.RequestJson);
    }

    [Theory]
    [InlineData(ExecutionerOutcome.AuthorizationDenied, "denied_code", "Denied safely.")]
    [InlineData(ExecutionerOutcome.SubmissionRejected, "rejected_code", "Rejected safely.")]
    [InlineData(ExecutionerOutcome.Failed, "failed_code", "Failed safely.")]
    public async Task MismatchedCorrelationCannotBecomeAnotherRequestOutcome(
        ExecutionerOutcome outcome,
        string errorCode,
        string error)
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "another-request", outcome,
                ErrorCode: errorCode,
                Error: error))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-original");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, result.Status);
        Assert.Equal("correlation_mismatch", result.ErrorCode);
        Assert.Equal("Execution failed.", result.Error);
        Assert.Null(result.Output);
    }

    [Fact]
    public async Task ConcurrentOutOfOrderResponsesRemainIsolatedByCorrelationId()
    {
        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            // Deliberately complete later requests first to expose any shared response state.
            var delay = request.CorrelationId switch
            {
                "corr-one" => 60,
                "corr-two" => 30,
                _ => 1
            };
            await Task.Delay(delay);

            var response = request.CorrelationId switch
            {
                "corr-one" => new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded, Output: "output-one"),
                "corr-two" => new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Remote denial detail."),
                "corr-three" => new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Failed,
                    ErrorCode: "remote_failure", Error: "Remote failure detail."),
                _ => throw new InvalidOperationException("Unexpected correlation identifier.")
            };

            return ExecutionerProtocolJson.SerializeResponse(response);
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-one",
                2 => "corr-two",
                3 => "corr-three",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var firstTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var secondTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var thirdTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        var results = await Task.WhenAll(firstTask, secondTask, thirdTask);

        Assert.Equal(ExecutionStatus.Succeeded, results[0].Status);
        Assert.Equal("output-one", results[0].Output);
        Assert.Null(results[0].ErrorCode);

        Assert.Equal(ExecutionStatus.AuthorizationDenied, results[1].Status);
        Assert.Equal("authorization_denied", results[1].ErrorCode);
        Assert.Null(results[1].Output);
        Assert.DoesNotContain("Remote", results[1].Error ?? string.Empty);

        Assert.Equal(ExecutionStatus.Failed, results[2].Status);
        Assert.Equal("execution_failed", results[2].ErrorCode);
        Assert.Null(results[2].Output);
        Assert.DoesNotContain("Remote", results[2].Error ?? string.Empty);
    }

    [Fact]
    public async Task SequentialOutcomesDoNotRetainPreviousResponseData()
    {
        var responses = new Queue<ExecutionerResponseEnvelope>(
        [
            new("corr-first", ExecutionerOutcome.Succeeded, Output: "first-output"),
            new("corr-second", ExecutionerOutcome.AuthorizationDenied,
                ErrorCode: "remote_denial", Error: "Remote denial detail."),
            new("corr-third", ExecutionerOutcome.Succeeded, Output: "third-output")
        ]);

        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            var response = responses.Dequeue();
            Assert.Equal(request.CorrelationId, response.CorrelationId);
            return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(response));
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-first",
                2 => "corr-second",
                3 => "corr-third",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None);
        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None);
        var third = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-output", first.Output);

        Assert.Equal(ExecutionStatus.AuthorizationDenied, second.Status);
        Assert.Null(second.Output);
        Assert.Equal("authorization_denied", second.ErrorCode);

        Assert.Equal(ExecutionStatus.Succeeded, third.Status);
        Assert.Equal("third-output", third.Output);
        Assert.Null(third.ErrorCode);
        Assert.Null(third.Error);
    }

    [Fact]
    public async Task ConcurrentTransportFailureDoesNotContaminateSuccessfulRequest()
    {
        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (request.CorrelationId == "corr-failing")
            {
                await Task.Delay(30);
                throw new InvalidOperationException("Sensitive failing endpoint detail.");
            }

            if (request.CorrelationId == "corr-success")
            {
                await Task.Delay(5);
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded, Output: "independent-success"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-failing",
                2 => "corr-success",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var failingTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var successfulTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var results = await Task.WhenAll(failingTask, successfulTask);

        Assert.Equal(ExecutionStatus.Failed, results[0].Status);
        Assert.Equal("execution_failed", results[0].ErrorCode);
        Assert.Equal("Execution failed.", results[0].Error);
        Assert.Null(results[0].Output);
        Assert.DoesNotContain("Sensitive", results[0].Error ?? string.Empty);

        Assert.Equal(ExecutionStatus.Succeeded, results[1].Status);
        Assert.Equal("independent-success", results[1].Output);
        Assert.Null(results[1].ErrorCode);
        Assert.Null(results[1].Error);
    }

    [Fact]
    public async Task SuccessfulRequestRecoversAfterPreviousTransportFailure()
    {
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (request.CorrelationId == "corr-first-failure")
            {
                return Task.FromException<string>(
                    new InvalidOperationException("Previous request transport secret."));
            }

            if (request.CorrelationId == "corr-second-success")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId, ExecutionerOutcome.Succeeded, Output: "recovered-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-first-failure",
                2 => "corr-second-success",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None);
        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Failed, first.Status);
        Assert.Equal("execution_failed", first.ErrorCode);
        Assert.Equal("Execution failed.", first.Error);
        Assert.Null(first.Output);
        Assert.DoesNotContain("Previous request", first.Error ?? string.Empty);

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("recovered-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }


    [Fact]
    public async Task ConcurrentCancellationDoesNotContaminateIndependentRequest()
    {
        using var cancellation = new CancellationTokenSource();
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, token) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            if (request.CorrelationId == "corr-cancelled")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("Cancelled transport unexpectedly completed.");
            }

            if (request.CorrelationId == "corr-independent")
            {
                await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded, Output: "independent-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled",
                2 => "corr-independent",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var independentTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);
        var independent = await independentTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, independent.Status);
        Assert.Equal("independent-output", independent.Output);
        Assert.Null(independent.ErrorCode);
        Assert.Null(independent.Error);
    }

    [Fact]
    public async Task SubsequentRequestsRemainUsableAfterPreviousRequestCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var transport = new StubTransport(async (requestJson, token) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (request.CorrelationId == "corr-cancel-first")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("Cancelled transport unexpectedly completed.");
            }

            if (request.CorrelationId is "corr-after-cancel-one" or "corr-after-cancel-two")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: request.CorrelationId == "corr-after-cancel-one" ? "output-one" : "output-two"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancel-first",
                2 => "corr-after-cancel-one",
                3 => "corr-after-cancel-two",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None);
        var third = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("output-one", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);

        Assert.Equal(ExecutionStatus.Succeeded, third.Status);
        Assert.Equal("output-two", third.Output);
        Assert.Null(third.ErrorCode);
        Assert.Null(third.Error);
    }



    [Fact]
    public async Task ConcurrentCallerCancellationDoesNotOverrideIndependentTransportFailure()
    {
        using var cancellation = new CancellationTokenSource();
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFailure = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, token) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            if (request.CorrelationId == "corr-cancelled-peer")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("Cancelled request unexpectedly completed.");
            }

            if (request.CorrelationId == "corr-independent-failure")
            {
                await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await releaseFailure.Task.WaitAsync(TimeSpan.FromSeconds(5));
                throw new InvalidOperationException("Sensitive independent transport endpoint detail.");
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-peer",
                2 => "corr-independent-failure",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var failedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        releaseFailure.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);
        var failed = await failedTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, failed.Status);
        Assert.Equal("execution_failed", failed.ErrorCode);
        Assert.Equal("Execution failed.", failed.Error);
        Assert.Null(failed.Output);
        Assert.DoesNotContain("Sensitive", failed.Error ?? string.Empty);
        Assert.DoesNotContain("endpoint detail", failed.Error ?? string.Empty);
    }

    [Fact]
    public async Task ConcurrentMalformedResponseDoesNotContaminateIndependentSuccessfulRequest()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseMalformedResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-malformed-response")
            {
                await releaseMalformedResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return "{malformed independent response";
            }

            if (request.CorrelationId == "corr-valid-response")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded, Output: "isolated-success-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-malformed-response",
                2 => "corr-valid-response",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var malformedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var successfulTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        releaseMalformedResponse.TrySetResult();

        var results = await Task.WhenAll(malformedTask, successfulTask)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, results[0].Status);
        Assert.Equal("invalid_executioner_response", results[0].ErrorCode);
        Assert.Equal("Execution failed.", results[0].Error);
        Assert.Null(results[0].Output);
        Assert.DoesNotContain("malformed", results[0].Error ?? string.Empty);

        Assert.Equal(ExecutionStatus.Succeeded, results[1].Status);
        Assert.Equal("isolated-success-output", results[1].Output);
        Assert.Null(results[1].ErrorCode);
        Assert.Null(results[1].Error);
    }


    [Fact]
    public async Task ConcurrentMismatchedCorrelationFailsOnlyItsOwnRequestWhenResponsesCompleteOutOfOrder()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseMismatchedResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-mismatched-caller")
            {
                await releaseMismatchedResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                // This response belongs to the peer, not to the request awaiting it.
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    "corr-independent-peer", ExecutionerOutcome.Succeeded,
                    Output: "must-not-cross-request-boundary"));
            }

            if (request.CorrelationId == "corr-independent-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "peer-owned-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-mismatched-caller",
                2 => "corr-independent-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var mismatchedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(mismatchedTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("peer-owned-output", peer.Output);
        Assert.Null(peer.ErrorCode);
        Assert.Null(peer.Error);

        releaseMismatchedResponse.TrySetResult();
        var mismatched = await mismatchedTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, mismatched.Status);
        Assert.Equal("correlation_mismatch", mismatched.ErrorCode);
        Assert.Equal("Execution failed.", mismatched.Error);
        Assert.Null(mismatched.Output);
        Assert.DoesNotContain("must-not-cross", mismatched.Output ?? string.Empty);
    }


    [Fact]
    public async Task ConcurrentMissingCorrelationFailsOnlyItsOwnRequestWhenResponsesCompleteOutOfOrder()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseMissingCorrelationResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-missing-caller")
            {
                await releaseMissingCorrelationResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                // A syntactically valid response without the required correlation identifier.
                return """{"protocolVersion":1,"outcome":"succeeded","output":"must-not-be-accepted"}""";
            }

            if (request.CorrelationId == "corr-correlated-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "peer-owned-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-missing-caller",
                2 => "corr-correlated-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var missingTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(missingTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("peer-owned-output", peer.Output);
        Assert.Null(peer.ErrorCode);
        Assert.Null(peer.Error);

        releaseMissingCorrelationResponse.TrySetResult();
        var missing = await missingTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, missing.Status);
        Assert.Equal("invalid_executioner_response", missing.ErrorCode);
        Assert.Equal("Execution failed.", missing.Error);
        Assert.Null(missing.Output);
        Assert.DoesNotContain("must-not-be-accepted", missing.Output ?? string.Empty);
    }

    [Fact]
    public async Task ConcurrentInvalidCorrelationFailsOnlyItsOwnRequestWhenResponsesCompleteOutOfOrder()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseInvalidCorrelationResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-invalid-caller")
            {
                await releaseInvalidCorrelationResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                // An empty correlation identifier is invalid and must never be accepted as a response.
                return """{"protocolVersion":1,"correlationId":"","outcome":"succeeded","output":"must-not-be-accepted"}""";
            }

            if (request.CorrelationId == "corr-valid-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "peer-owned-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-invalid-caller",
                2 => "corr-valid-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var invalidTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(invalidTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("peer-owned-output", peer.Output);
        Assert.Null(peer.ErrorCode);
        Assert.Null(peer.Error);

        releaseInvalidCorrelationResponse.TrySetResult();
        var invalid = await invalidTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, invalid.Status);
        Assert.Equal("invalid_executioner_response", invalid.ErrorCode);
        Assert.Equal("Execution failed.", invalid.Error);
        Assert.Null(invalid.Output);
        Assert.DoesNotContain("must-not-be-accepted", invalid.Output ?? string.Empty);
    }



    [Fact]
    public async Task ConcurrentCorrelationFailureDoesNotContaminateIndependentAuthorizationDenial()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseInvalidCorrelationResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-invalid-caller")
            {
                await releaseInvalidCorrelationResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return """{"protocolVersion":1,"correlationId":" ","outcome":"succeeded","output":"must-not-be-accepted"}""";
            }

            if (request.CorrelationId == "corr-denied-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Sensitive remote authorization detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-invalid-caller",
                2 => "corr-denied-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var invalidTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var deniedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var denied = await deniedTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(invalidTask.IsCompleted);
        Assert.Equal(ExecutionStatus.AuthorizationDenied, denied.Status);
        Assert.Equal("authorization_denied", denied.ErrorCode);
        Assert.Null(denied.Output);
        Assert.DoesNotContain("Sensitive", denied.Error ?? string.Empty);
        Assert.DoesNotContain("remote", denied.Error ?? string.Empty);

        releaseInvalidCorrelationResponse.TrySetResult();
        var invalid = await invalidTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, invalid.Status);
        Assert.Equal("invalid_executioner_response", invalid.ErrorCode);
        Assert.Equal("Execution failed.", invalid.Error);
        Assert.Null(invalid.Output);
    }


    [Fact]
    public async Task ConcurrentDistinctOutcomesRemainIsolatedWhenResponsesCompleteInReverseOrder()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSuccessResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-delayed-success")
            {
                await releaseSuccessResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "success-owned-output"));
            }

            if (request.CorrelationId == "corr-first-denial")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Sensitive remote denial detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-delayed-success",
                2 => "corr-first-denial",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var successTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var deniedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var denied = await deniedTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.AuthorizationDenied, denied.Status);
        Assert.Equal("authorization_denied", denied.ErrorCode);
        Assert.Null(denied.Output);
        Assert.DoesNotContain("Sensitive", denied.Error ?? string.Empty);
        Assert.DoesNotContain("remote", denied.Error ?? string.Empty);

        releaseSuccessResponse.TrySetResult();
        var success = await successTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, success.Status);
        Assert.Equal("success-owned-output", success.Output);
        Assert.Null(success.ErrorCode);
        Assert.Null(success.Error);
    }


    [Fact]
    public async Task ConcurrentFailureMetadataRemainsIsolatedFromSuccessfulResponseUnderReversedCompletion()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSuccessResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-delayed-success")
            {
                await releaseSuccessResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "only-success-caller-output"));
            }

            if (request.CorrelationId == "corr-fast-failure")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Failed,
                    ErrorCode: "remote_failure", Error: "Sensitive remote host and diagnostic detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-delayed-success",
                2 => "corr-fast-failure",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var successTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var failureTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var failure = await failureTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Failed, failure.Status);
        Assert.Equal("execution_failed", failure.ErrorCode);
        Assert.Equal("Execution failed.", failure.Error);
        Assert.Null(failure.Output);
        Assert.DoesNotContain("Sensitive", failure.Error ?? string.Empty);
        Assert.DoesNotContain("remote host", failure.Error ?? string.Empty);

        releaseSuccessResponse.TrySetResult();
        var success = await successTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, success.Status);
        Assert.Equal("only-success-caller-output", success.Output);
        Assert.Null(success.ErrorCode);
        Assert.Null(success.Error);
    }


    [Fact]
    public async Task ConcurrentDistinctNonSuccessOutcomesRemainIsolatedWhenResponsesCompleteInReverseOrder()
    {
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDenialResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-delayed-denial")
            {
                await releaseDenialResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Sensitive remote authorization detail."));
            }

            if (request.CorrelationId == "corr-fast-failure")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Failed,
                    ErrorCode: "remote_failure", Error: "Sensitive remote execution detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-delayed-denial",
                2 => "corr-fast-failure",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var denialTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var failureTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var failure = await failureTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(denialTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Failed, failure.Status);
        Assert.Equal("execution_failed", failure.ErrorCode);
        Assert.Equal("Execution failed.", failure.Error);
        Assert.Null(failure.Output);
        Assert.DoesNotContain("Sensitive", failure.Error ?? string.Empty);

        releaseDenialResponse.TrySetResult();
        var denial = await denialTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.AuthorizationDenied, denial.Status);
        Assert.Equal("authorization_denied", denial.ErrorCode);
        Assert.Null(denial.Output);
        Assert.DoesNotContain("Sensitive", denial.Error ?? string.Empty);
    }


    [Fact]
    public async Task ConcurrentMixedOutcomesRemainIsolatedAcrossThreeReverseOrderedResponses()
    {
        var allRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDenialResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSuccessResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 3)
                allRequestsEntered.TrySetResult();

            await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-reverse-success")
            {
                await releaseSuccessResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "success-owned-output"));
            }

            if (request.CorrelationId == "corr-reverse-denial")
            {
                await releaseDenialResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Sensitive remote denial detail."));
            }

            if (request.CorrelationId == "corr-reverse-failure")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Failed,
                    ErrorCode: "remote_failure", Error: "Sensitive remote failure detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-reverse-success",
                2 => "corr-reverse-denial",
                3 => "corr-reverse-failure",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var successTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var denialTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var failureTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var failure = await failureTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(denialTask.IsCompleted);
        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Failed, failure.Status);
        Assert.Equal("execution_failed", failure.ErrorCode);
        Assert.Equal("Execution failed.", failure.Error);
        Assert.Null(failure.Output);
        Assert.DoesNotContain("Sensitive", failure.Error ?? string.Empty);

        releaseDenialResponse.TrySetResult();
        var denial = await denialTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.AuthorizationDenied, denial.Status);
        Assert.Equal("authorization_denied", denial.ErrorCode);
        Assert.Null(denial.Output);
        Assert.DoesNotContain("Sensitive", denial.Error ?? string.Empty);

        releaseSuccessResponse.TrySetResult();
        var success = await successTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ExecutionStatus.Succeeded, success.Status);
        Assert.Equal("success-owned-output", success.Output);
        Assert.Null(success.ErrorCode);
        Assert.Null(success.Error);
    }


    [Fact]
    public async Task ConcurrentCallerCancellationDoesNotContaminateIndependentSuccessAndDenialOutcomes()
    {
        using var cancellation = new CancellationTokenSource();
        var allRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSuccessResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, token) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 3)
                allRequestsEntered.TrySetResult();

            await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-cancelled-caller")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("Cancelled transport unexpectedly completed.");
            }

            if (request.CorrelationId == "corr-independent-success")
            {
                await releaseSuccessResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "independent-success-output"));
            }

            if (request.CorrelationId == "corr-independent-denial")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.AuthorizationDenied,
                    ErrorCode: "remote_denial", Error: "Sensitive remote authorization detail."));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-caller",
                2 => "corr-independent-success",
                3 => "corr-independent-denial",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var successTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var denialTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);

        var denial = await denialTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.AuthorizationDenied, denial.Status);
        Assert.Equal("authorization_denied", denial.ErrorCode);
        Assert.Null(denial.Output);
        Assert.DoesNotContain("Sensitive", denial.Error ?? string.Empty);

        releaseSuccessResponse.TrySetResult();
        var success = await successTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, success.Status);
        Assert.Equal("independent-success-output", success.Output);
        Assert.Null(success.ErrorCode);
        Assert.Null(success.Error);
    }


    [Fact]
    public async Task ConcurrentCancellationAndTransportFailureDoNotContaminateIndependentSuccess()
    {
        using var cancellation = new CancellationTokenSource();
        var allRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseTransportFailure = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSuccessResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, token) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 3)
                allRequestsEntered.TrySetResult();

            await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-cancelled-peer")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                throw new InvalidOperationException("Cancelled transport unexpectedly completed.");
            }

            if (request.CorrelationId == "corr-failing-peer")
            {
                await releaseTransportFailure.Task.WaitAsync(TimeSpan.FromSeconds(5));
                throw new InvalidOperationException("Sensitive transport endpoint diagnostics.");
            }

            if (request.CorrelationId == "corr-success-peer")
            {
                await releaseSuccessResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "independent-success-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-peer",
                2 => "corr-failing-peer",
                3 => "corr-success-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var failedTask = executor.ExecuteAsync(Operation(), CancellationToken.None);
        var successTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await allRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        releaseTransportFailure.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);
        var failed = await failedTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(successTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Failed, failed.Status);
        Assert.Equal("execution_failed", failed.ErrorCode);
        Assert.Equal("Execution failed.", failed.Error);
        Assert.Null(failed.Output);
        Assert.DoesNotContain("Sensitive", failed.Error ?? string.Empty);
        Assert.DoesNotContain("endpoint", failed.Error ?? string.Empty);

        releaseSuccessResponse.TrySetResult();
        var success = await successTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, success.Status);
        Assert.Equal("independent-success-output", success.Output);
        Assert.Null(success.ErrorCode);
        Assert.Null(success.Error);
    }


    [Fact]
    public async Task LateSuccessfulTransportResponseAfterCallerCancellationIsDiscardedWithoutAffectingPeer()
    {
        using var cancellation = new CancellationTokenSource();
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLateResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            if (request.CorrelationId == "corr-cancelled-late-response")
            {
                // Deliberately ignore the transport token to simulate a late successful completion.
                await releaseLateResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "must-not-be-returned-after-cancellation"));
            }

            if (request.CorrelationId == "corr-independent-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "peer-owned-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-late-response",
                2 => "corr-independent-peer",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(cancelledTask.IsCompleted);
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("peer-owned-output", peer.Output);
        Assert.Null(peer.ErrorCode);
        Assert.Null(peer.Error);

        cancellation.Cancel();
        releaseLateResponse.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);
    }


    [Fact]
    public async Task AdapterRemainsReusableAfterLateResponseIsDiscardedForCancelledCaller()
    {
        using var cancellation = new CancellationTokenSource();
        var bothRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLateResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (Interlocked.Increment(ref enteredCount) == 2)
                bothRequestsEntered.TrySetResult();

            if (request.CorrelationId == "corr-cancelled-reusable")
            {
                await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await releaseLateResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "stale-cancelled-output"));
            }

            if (request.CorrelationId == "corr-first-peer")
            {
                await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "first-peer-output"));
            }

            if (request.CorrelationId == "corr-fresh-after-cancel")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "fresh-request-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-reusable",
                2 => "corr-first-peer",
                3 => "corr-fresh-after-cancel",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("first-peer-output", peer.Output);

        cancellation.Cancel();
        releaseLateResponse.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);

        var fresh = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, fresh.Status);
        Assert.Equal("fresh-request-output", fresh.Output);
        Assert.Null(fresh.ErrorCode);
        Assert.Null(fresh.Error);
    }


    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterCancelledLateResponse()
    {
        using var cancellation = new CancellationTokenSource();
        var bothInitialRequestsEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseLateResponse = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var enteredCount = 0;

        var transport = new StubTransport(async (requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);
            if (request.CorrelationId is "corr-cancelled-repeated" or "corr-initial-peer")
            {
                if (Interlocked.Increment(ref enteredCount) == 2)
                    bothInitialRequestsEntered.TrySetResult();

                await bothInitialRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }

            if (request.CorrelationId == "corr-cancelled-repeated")
            {
                await releaseLateResponse.Task.WaitAsync(TimeSpan.FromSeconds(5));
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "stale-cancelled-output"));
            }

            if (request.CorrelationId == "corr-initial-peer")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "initial-peer-output"));
            }

            if (request.CorrelationId == "corr-sequential-first")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "sequential-first-output"));
            }

            if (request.CorrelationId == "corr-sequential-second")
            {
                return ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                    request.CorrelationId, ExecutionerOutcome.Succeeded,
                    Output: "sequential-second-output"));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var nextId = 0;
        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-cancelled-repeated",
                2 => "corr-initial-peer",
                3 => "corr-sequential-first",
                4 => "corr-sequential-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var cancelledTask = executor.ExecuteAsync(Operation(), cancellation.Token);
        var peerTask = executor.ExecuteAsync(Operation(), CancellationToken.None);

        await bothInitialRequestsEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var peer = await peerTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ExecutionStatus.Succeeded, peer.Status);
        Assert.Equal("initial-peer-output", peer.Output);

        cancellation.Cancel();
        releaseLateResponse.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledTask);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));
        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("sequential-first-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("sequential-second-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }


    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterMalformedResponse()
    {
        var nextId = 0;
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            if (request.CorrelationId == "corr-malformed-recovery")
                return Task.FromResult("{malformed response that must be rejected");

            if (request.CorrelationId == "corr-valid-after-malformed-first")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "first-valid-after-malformed-output")));
            }

            if (request.CorrelationId == "corr-valid-after-malformed-second")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "second-valid-after-malformed-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-malformed-recovery",
                2 => "corr-valid-after-malformed-first",
                3 => "corr-valid-after-malformed-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var malformed = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, malformed.Status);
        Assert.Equal("invalid_executioner_response", malformed.ErrorCode);
        Assert.Equal("Execution failed.", malformed.Error);
        Assert.Null(malformed.Output);
        Assert.DoesNotContain("malformed", malformed.Error ?? string.Empty);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-valid-after-malformed-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("second-valid-after-malformed-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }



    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterMismatchedCorrelationResponse()
    {
        var nextId = 0;
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            if (request.CorrelationId == "corr-mismatched-recovery")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        "corr-unrelated-response",
                        ExecutionerOutcome.Succeeded,
                        Output: "must-not-be-returned-from-mismatched-response")));
            }

            if (request.CorrelationId == "corr-valid-after-mismatch-first")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "first-valid-after-mismatch-output")));
            }

            if (request.CorrelationId == "corr-valid-after-mismatch-second")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "second-valid-after-mismatch-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-mismatched-recovery",
                2 => "corr-valid-after-mismatch-first",
                3 => "corr-valid-after-mismatch-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var mismatched = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, mismatched.Status);
        Assert.Equal("correlation_mismatch", mismatched.ErrorCode);
        Assert.Equal("Execution failed.", mismatched.Error);
        Assert.Null(mismatched.Output);
        Assert.DoesNotContain("unrelated", mismatched.Error ?? string.Empty);
        Assert.DoesNotContain("must-not-be-returned", mismatched.Output ?? string.Empty);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-valid-after-mismatch-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("second-valid-after-mismatch-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }


    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterMissingCorrelationResponse()
    {
        var nextId = 0;
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            if (request.CorrelationId == "corr-missing-recovery")
            {
                // A syntactically valid response that omits its required correlation identifier.
                return Task.FromResult("""{"protocolVersion":1,"outcome":"succeeded","output":"must-not-be-accepted-from-missing-correlation"}""");
            }

            if (request.CorrelationId == "corr-valid-after-missing-first")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "first-valid-after-missing-output")));
            }

            if (request.CorrelationId == "corr-valid-after-missing-second")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "second-valid-after-missing-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-missing-recovery",
                2 => "corr-valid-after-missing-first",
                3 => "corr-valid-after-missing-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var missing = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, missing.Status);
        Assert.Equal("invalid_executioner_response", missing.ErrorCode);
        Assert.Equal("Execution failed.", missing.Error);
        Assert.Null(missing.Output);
        Assert.DoesNotContain("must-not-be-accepted", missing.Output ?? string.Empty);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-valid-after-missing-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("second-valid-after-missing-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }


    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterInvalidCorrelationResponse()
    {
        var nextId = 0;
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            if (request.CorrelationId == "corr-invalid-recovery")
            {
                // An empty correlation identifier is present but invalid; its output must be rejected.
                return Task.FromResult("""{"protocolVersion":1,"correlationId":"","outcome":"succeeded","output":"must-not-be-accepted-from-invalid-correlation"}""");
            }

            if (request.CorrelationId == "corr-valid-after-invalid-first")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "first-valid-after-invalid-output")));
            }

            if (request.CorrelationId == "corr-valid-after-invalid-second")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "second-valid-after-invalid-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-invalid-recovery",
                2 => "corr-valid-after-invalid-first",
                3 => "corr-valid-after-invalid-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var invalid = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, invalid.Status);
        Assert.Equal("invalid_executioner_response", invalid.ErrorCode);
        Assert.Equal("Execution failed.", invalid.Error);
        Assert.Null(invalid.Output);
        Assert.DoesNotContain("must-not-be-accepted", invalid.Output ?? string.Empty);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-valid-after-invalid-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("second-valid-after-invalid-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }



    [Fact]
    public async Task MultipleSequentialRequestsRemainIsolatedAfterInvalidOutcomeResponse()
    {
        var nextId = 0;
        var transport = new StubTransport((requestJson, _) =>
        {
            var request = ExecutionerProtocolJson.DeserializeRequest(requestJson);

            if (request.CorrelationId == "corr-invalid-outcome-recovery")
            {
                // The response has a valid correlation ID but an unsupported outcome.
                return Task.FromResult("""{"protocolVersion":1,"correlationId":"corr-invalid-outcome-recovery","outcome":"unexpected_outcome","output":"must-not-be-accepted-from-invalid-outcome"}""");
            }

            if (request.CorrelationId == "corr-valid-after-invalid-outcome-first")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "first-valid-after-invalid-outcome-output")));
            }

            if (request.CorrelationId == "corr-valid-after-invalid-outcome-second")
            {
                return Task.FromResult(ExecutionerProtocolJson.SerializeResponse(
                    new ExecutionerResponseEnvelope(
                        request.CorrelationId,
                        ExecutionerOutcome.Succeeded,
                        Output: "second-valid-after-invalid-outcome-output")));
            }

            throw new InvalidOperationException("Unexpected correlation identifier.");
        });

        var executor = new ExecutionerProtocolExecutor(
            transport,
            () => Interlocked.Increment(ref nextId) switch
            {
                1 => "corr-invalid-outcome-recovery",
                2 => "corr-valid-after-invalid-outcome-first",
                3 => "corr-valid-after-invalid-outcome-second",
                _ => throw new InvalidOperationException("Unexpected request count.")
            });

        var invalid = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Failed, invalid.Status);
        Assert.Equal("invalid_executioner_response", invalid.ErrorCode);
        Assert.Equal("Execution failed.", invalid.Error);
        Assert.Null(invalid.Output);
        Assert.DoesNotContain("must-not-be-accepted", invalid.Output ?? string.Empty);

        var first = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, first.Status);
        Assert.Equal("first-valid-after-invalid-outcome-output", first.Output);
        Assert.Null(first.ErrorCode);
        Assert.Null(first.Error);

        var second = await executor.ExecuteAsync(Operation(), CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(ExecutionStatus.Succeeded, second.Status);
        Assert.Equal("second-valid-after-invalid-outcome-output", second.Output);
        Assert.Null(second.ErrorCode);
        Assert.Null(second.Error);
    }

}
