using System.Text.Json;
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
    }

    [Theory]
    [InlineData(ExecutionerOutcome.AuthorizationDenied, ExecutionStatus.AuthorizationDenied)]
    [InlineData(ExecutionerOutcome.SubmissionRejected, ExecutionStatus.SubmissionRejected)]
    [InlineData(ExecutionerOutcome.Failed, ExecutionStatus.Failed)]
    public async Task MapsNonSuccessOutcomesWithoutExposingRemoteDiagnostics(
        ExecutionerOutcome outcome, ExecutionStatus expectedStatus)
    {
        var transport = new StubTransport((_, _) => Task.FromResult(
            ExecutionerProtocolJson.SerializeResponse(new ExecutionerResponseEnvelope(
                "corr-test", outcome,
                ErrorCode: "remote_internal_detail",
                Error: "Remote stack or infrastructure detail."))));
        var executor = new ExecutionerProtocolExecutor(transport, () => "corr-test");

        var result = await executor.ExecuteAsync(Operation(), CancellationToken.None);

        Assert.Equal(expectedStatus, result.Status);
        Assert.Null(result.Output);
        Assert.DoesNotContain("Remote", result.Error ?? string.Empty);
        Assert.DoesNotContain("remote_internal_detail", result.ErrorCode ?? string.Empty);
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

}