namespace Dewit.Core;

public sealed class RunRecord
{
    public required string RunId { get; init; }
    public required BlueprintRecord Blueprint { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset FinishedAt { get; init; }
    public long DurationMs { get; init; }
    public required RunSummary Summary { get; init; }
    public IReadOnlyList<TaskRecord> Tasks { get; init; } = [];

    public static RunRecord Create(Blueprint blueprint, string blueprintPath, DateTimeOffset startedAt, DateTimeOffset finishedAt, IReadOnlyList<TaskResult> results)
    {
        var taskById = blueprint.Tasks.ToDictionary(task => task.Id, StringComparer.OrdinalIgnoreCase);
        return new RunRecord
        {
            RunId = $"{startedAt:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}"[..23],
            Blueprint = new BlueprintRecord
            {
                Name = blueprint.Name,
                Path = Path.GetFullPath(blueprintPath)
            },
            StartedAt = startedAt,
            FinishedAt = finishedAt,
            DurationMs = (long)(finishedAt - startedAt).TotalMilliseconds,
            Summary = RunSummary.FromResults(results),
            Tasks = results.Select(result =>
            {
                taskById.TryGetValue(result.TaskId, out var task);
                return new TaskRecord
                {
                    Id = result.TaskId,
                    Name = task?.DisplayName ?? result.TaskId,
                    Action = task?.Action ?? string.Empty,
                    Status = result.Status,
                    Changed = result.Changed,
                    Message = result.Message,
                    DurationMs = (long)result.Duration.TotalMilliseconds,
                    Attempts = result.Attempts,
                    Output = result.Output
                };
            }).ToList()
        };
    }
}

public sealed class BlueprintRecord
{
    public required string Name { get; init; }
    public required string Path { get; init; }
}

public sealed class RunSummary
{
    public int Ok { get; init; }
    public int Changed { get; init; }
    public int Skipped { get; init; }
    public int Failed { get; init; }

    public static RunSummary FromResults(IReadOnlyList<TaskResult> results) => new()
    {
        Ok = results.Count(result => result.Status == "ok"),
        Changed = results.Count(result => result.Status == "changed"),
        Skipped = results.Count(result => result.Status == "skipped"),
        Failed = results.Count(result => result.Status == "failed")
    };
}

public sealed class TaskRecord
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Action { get; init; }
    public required string Status { get; init; }
    public bool Changed { get; init; }
    public string Message { get; init; } = string.Empty;
    public long DurationMs { get; init; }
    public int Attempts { get; init; } = 1;
    public object? Output { get; init; }
}
