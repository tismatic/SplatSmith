using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class BlueprintValidatorTests
{
    [Fact]
    public void Validate_FailsUnknownDependency()
    {
        var blueprint = new Blueprint
        {
            Name = "Bad",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "child",
                    Action = "log",
                    ActionValue = "hello",
                    DependsOn = ["missing"]
                }
            ]
        };

        var errors = new BlueprintValidator().Validate(blueprint);

        Assert.Contains(errors, error => error.Contains("unknown task 'missing'", StringComparison.OrdinalIgnoreCase));
    }
}
