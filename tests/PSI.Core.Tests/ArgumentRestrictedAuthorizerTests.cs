using System.Text.Json;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ArgumentRestrictedAuthorizerTests
{
    private static Dictionary<string, JsonElement> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    private static ValidatedOperation Op(string json) =>
        new("Get-Service", "Management", "Name", Args(json));

    private static ArgumentRestrictedAuthorizer Policy() => new(
        new AllowListAuthorizer(new[] { new OperationGrant("caller", "Get-Service", "Management", "Name") }),
        Args("{\"Name\":\"Spooler\"}"));

    [Fact]
    public void ExactMatchAllowed()
    {
        Assert.Equal(AuthorizationDecision.Allowed, Policy().Authorize(Op("{\"Name\":\"Spooler\"}"), "caller").Decision);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Name\":\"Other\"}")]
    [InlineData("{\"Name\":\"Spooler\",\"Force\":true}")]
    [InlineData("{\"Name\":[\"Spooler\"]}")]
    public void DifferentArgumentsDenied(string json)
    {
        Assert.Equal(AuthorizationDecision.Denied, Policy().Authorize(Op(json), "caller").Decision);
    }

    [Fact]
    public void MatchingArgumentsCannotOverrideDenial()
    {
        Assert.Equal(AuthorizationDecision.Denied, Policy().Authorize(Op("{\"Name\":\"Spooler\"}"), "other").Decision);
    }

    [Fact]
    public void ComplexPolicyValuesRejected()
    {
        Assert.Throws<ArgumentException>(() => new ArgumentRestrictedAuthorizer(new DenyAllAuthorizer(), Args("{\"Name\":[]}")));
    }
}
