using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class DewitRunnerTests
{
    [Fact]
    public async Task RunAsync_RendersLaterTasksWithPreviousStdout()
    {
        var blueprint = new Blueprint
        {
            Name = "Output Test",
            Vars = new Dictionary<string, object?> { ["prefix"] = "Captured" },
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "first",
                    Action = "shell",
                    ActionValue = "echo hello"
                },
                new TaskDefinition
                {
                    Id = "second",
                    Action = "log",
                    ActionValue = "{{ prefix }} {{ tasks.first.stdout }}",
                    DependsOn = ["first"]
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("changed", results[0].Status);
        Assert.Equal("ok", results[1].Status);
        Assert.Equal("Captured hello", results[1].Message);
    }

    [Fact]
    public async Task RunAsync_SkipsTaskWhenDependencyFails()
    {
        var blueprint = new Blueprint
        {
            Name = "Dependency Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "fail",
                    Action = "process",
                    ActionValue = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
                    Args = OperatingSystem.IsWindows() ? ["/c", "exit", "1"] : ["-c", "exit 1"]
                },
                new TaskDefinition
                {
                    Id = "after",
                    Action = "log",
                    ActionValue = "should skip",
                    DependsOn = ["fail"]
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("failed", results[0].Status);
        Assert.Equal("skipped", results[1].Status);
    }
}
