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
}
