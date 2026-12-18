using System.Text.Json;
using PSI.Core.Models;
using Xunit;

namespace PSI.Core.Tests;

public class ScalarBindingPlanTests
{
    private static ValidatedOperation Op(string json) => new("Get-Service", "Management", "Name",
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);

    [Fact]
    public void PreservesValuesAsData()
    {
        var plan = ScalarBindingPlan.Create(Op("{\"Name\":\"a; b\",\"Force\":true,\"Count\":3,\"Other\":null}"));
        Assert.Equal("a; b", plan.Parameters["Name"]);
        Assert.Equal(true, plan.Parameters["Force"]);
        Assert.Equal(3L, plan.Parameters["Count"]);
        Assert.Null(plan.Parameters["Other"]);
        Assert.Equal("Get-Service", plan.CommandName);
    }

    [Theory]
    [InlineData("{\"Name\":[]}")]
    [InlineData("{\"Name\":{}}")]
    [InlineData("{\"Name\":1.5}")]
    [InlineData("{\"Name\":9223372036854775808}")]
    public void UnsupportedValuesFailClosed(string json)
    {
        Assert.Throws<NotSupportedException>(() => ScalarBindingPlan.Create(Op(json)));
    }
}
