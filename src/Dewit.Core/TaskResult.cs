namespace Dewit.Core;

public sealed class TaskResult
{
    public required string TaskId { get; init; }
    public required string Status { get; init; }
    public bool Changed { get; init; }
    public string Message { get; init; } = string.Empty;
    public object? Output { get; init; }
    public TimeSpan Duration { get; init; }
    public int Attempts { get; init; } = 1;

    public bool IsSuccess => Status is "ok" or "changed";

    public static TaskResult Ok(string taskId, string message = "OK", object? output = null, TimeSpan duration = default) =>
        new() { TaskId = taskId, Status = "ok", Message = message, Output = output, Duration = duration };

    public static TaskResult ChangedResult(string taskId, string message = "Changed", object? output = null, TimeSpan duration = default) =>
        new() { TaskId = taskId, Status = "changed", Changed = true, Message = message, Output = output, Duration = duration };

    public static TaskResult Failed(string taskId, string message, object? output = null, TimeSpan duration = default) =>
        new() { TaskId = taskId, Status = "failed", Message = message, Output = output, Duration = duration };

    public static TaskResult Skipped(string taskId, string message) =>
        new() { TaskId = taskId, Status = "skipped", Message = message };

    public TaskResult WithAttempts(int attempts) => new()
    {
        TaskId = TaskId,
        Status = Status,
        Changed = Changed,
        Message = Message,
        Output = Output,
        Duration = Duration,
        Attempts = attempts
    };
}
