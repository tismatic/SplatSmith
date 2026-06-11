using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class RunRecordTests
{
    [Fact]
    public void Create_BuildsSummaryAndTaskRecords()
    {
        var blueprint = new Blueprint
        {
            Name = "Log Test",
            Tasks =
            [
                new TaskDefinition { Id = "one", Name = "First", Action = "log", ActionValue = "hello" },
                new TaskDefinition { Id = "two", Action = "process", ActionValue = "tool" },
                new TaskDefinition { Id = "three", Action = "log", ActionValue = "skip" }
            ]
        };

        var startedAt = DateTimeOffset.Parse("2026-06-11T10:00:00Z");
        var finishedAt = startedAt.AddSeconds(2);
        var results = new[]
        {
            TaskResult.Ok("one", "OK", duration: TimeSpan.FromMilliseconds(10)),
            TaskResult.ChangedResult("two", "Changed", new Dictionary<string, object?> { ["stdout"] = "done" }, TimeSpan.FromMilliseconds(20)).WithAttempts(3),
            TaskResult.Skipped("three", "Dependency failed")
        };

        var record = RunRecord.Create(blueprint, "test.yml", startedAt, finishedAt, results);

        Assert.Equal("Log Test", record.Blueprint.Name);
        Assert.Equal(2000, record.DurationMs);
        Assert.Equal(1, record.Summary.Ok);
        Assert.Equal(1, record.Summary.Changed);
        Assert.Equal(1, record.Summary.Skipped);
        Assert.Equal(0, record.Summary.Failed);
        Assert.Equal("First", record.Tasks[0].Name);
        Assert.Equal("process", record.Tasks[1].Action);
        Assert.Equal(20, record.Tasks[1].DurationMs);
        Assert.Equal(3, record.Tasks[1].Attempts);
    }
}
