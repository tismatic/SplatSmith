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
    public async Task RunAsync_ExposesRegisteredResultToLaterTasks()
    {
        var blueprint = new Blueprint
        {
            Name = "Register Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "first",
                    Action = "shell",
                    ActionValue = "echo registered-value",
                    Register = "captured"
                },
                new TaskDefinition
                {
                    Id = "second",
                    Action = "log",
                    ActionValue = "Registered {{ registers.captured.stdout }}",
                    DependsOn = ["first"]
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("Registered registered-value", results[1].Message);
    }

    [Fact]
    public async Task RunAsync_FailsTaskWhenFailedWhenEvaluatesTrue()
    {
        var blueprint = new Blueprint
        {
            Name = "Failed When Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "check",
                    Action = "shell",
                    ActionValue = "echo nameserver 1.1.1.1",
                    FailedWhen = "!contains(result.stdout, '8.8.8.8')"
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("failed", results[0].Status);
        Assert.Contains("failedWhen", results[0].Message);
    }

    [Fact]
    public async Task RunAsync_ChangedWhenFalseConvertsChangedToOk()
    {
        var blueprint = new Blueprint
        {
            Name = "Changed When Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "check",
                    Action = "shell",
                    ActionValue = "echo read-only-check",
                    ChangedWhen = "false"
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("ok", results[0].Status);
        Assert.False(results[0].Changed);
    }

    [Fact]
    public async Task RunAsync_ChangedWhenTrueConvertsOkToChanged()
    {
        var blueprint = new Blueprint
        {
            Name = "Changed When True Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "log",
                    Action = "log",
                    ActionValue = "did work",
                    ChangedWhen = "true"
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("changed", results[0].Status);
        Assert.True(results[0].Changed);
    }

    [Fact]
    public async Task RunAsync_FailsTaskWhenTimeoutExpires()
    {
        var blueprint = new Blueprint
        {
            Name = "Timeout Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "slow",
                    Action = "delay",
                    ActionValue = "1s",
                    Timeout = "10ms"
                }
            ]
        };

        var results = await new DewitRunner().RunAsync(blueprint);

        Assert.Equal("failed", results[0].Status);
        Assert.Contains("timed out", results[0].Message);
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
