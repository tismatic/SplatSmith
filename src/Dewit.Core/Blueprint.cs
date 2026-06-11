namespace Dewit.Core;

public sealed class Blueprint
{
    public string Name { get; init; } = "Untitled";
    public string BasePath { get; init; } = Directory.GetCurrentDirectory();
    public Dictionary<string, object?> Vars { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<TaskDefinition> Tasks { get; init; } = [];
}

public sealed class TaskDefinition
{
    public required string Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<string> DependsOn { get; init; } = [];
    public required string Action { get; init; }
    public object? ActionValue { get; init; }
    public IReadOnlyDictionary<string, object?> With { get; init; } = new Dictionary<string, object?>();
    public IReadOnlyList<string> Args { get; init; } = [];
    public string Register { get; init; } = string.Empty;
    public string FailedWhen { get; init; } = string.Empty;
    public string ChangedWhen { get; init; } = string.Empty;
    public string Timeout { get; init; } = string.Empty;
    public int Retries { get; init; } = 1;
    public string Delay { get; init; } = string.Empty;
    public string Until { get; init; } = string.Empty;
    public bool ShowOutput { get; init; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name;
}
