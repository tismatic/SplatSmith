using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dewit.Core;
using Spectre.Console;
using Spectre.Console.Cli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("dewit");
    config.AddCommand<ValidateCommand>("validate").WithDescription("Validate a Dewit blueprint.");
    config.AddCommand<PlanCommand>("plan").WithDescription("Print the task execution plan.");
    config.AddCommand<RunCommand>("run").WithDescription("Run a Dewit blueprint.");
});

return app.Run(args);

internal class BlueprintSettings : CommandSettings
{
    [CommandArgument(0, "<BLUEPRINT>")]
    [Description("Path to the blueprint YAML file.")]
    public string Blueprint { get; init; } = string.Empty;

    [CommandOption("-p|--params <PARAMS>")]
    [Description("Optional YAML params file.")]
    public string? Params { get; init; }
}

internal sealed class ValidateCommand : Command<BlueprintSettings>
{
    protected override int Execute(CommandContext context, BlueprintSettings settings, CancellationToken cancellationToken)
    {
        var (blueprint, errors) = LoadAndValidate(settings);
        if (errors.Count == 0)
        {
            AnsiConsole.MarkupLine($"[green]OK[/] Blueprint '{Markup.Escape(blueprint.Name)}' is valid.");
            return 0;
        }

        WriteErrors(errors);
        return 1;
    }

    internal static (Blueprint Blueprint, IReadOnlyList<string> Errors) LoadAndValidate(BlueprintSettings settings)
    {
        var loader = new BlueprintLoader();
        var blueprint = loader.Load(settings.Blueprint, new BlueprintLoadOptions { ParamsPath = settings.Params });
        var errors = new BlueprintValidator().Validate(blueprint);
        return (blueprint, errors);
    }

    internal static void WriteErrors(IReadOnlyList<string> errors)
    {
        AnsiConsole.MarkupLine("[red]Blueprint validation failed.[/]");
        foreach (var error in errors)
        {
            AnsiConsole.MarkupLine($"[red]-[/] {Markup.Escape(error)}");
        }
    }
}

internal sealed class PlanCommand : Command<BlueprintSettings>
{
    protected override int Execute(CommandContext context, BlueprintSettings settings, CancellationToken cancellationToken)
    {
        var (blueprint, errors) = ValidateCommand.LoadAndValidate(settings);
        if (errors.Count > 0)
        {
            ValidateCommand.WriteErrors(errors);
            return 1;
        }

        AnsiConsole.Write(new Rule($"[bold]PLAN: {Markup.Escape(blueprint.Name)}[/]").RuleStyle("grey"));
        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("#");
        table.AddColumn("Task");
        table.AddColumn("Action");
        table.AddColumn("Depends On");

        for (var i = 0; i < blueprint.Tasks.Count; i++)
        {
            var task = blueprint.Tasks[i];
            table.AddRow(
                (i + 1).ToString(),
                Markup.Escape(task.DisplayName),
                Markup.Escape(task.Action),
                Markup.Escape(task.DependsOn.Count == 0 ? "-" : string.Join(", ", task.DependsOn)));
        }

        AnsiConsole.Write(table);
        return 0;
    }
}

internal sealed class RunCommand : AsyncCommand<RunSettings>
{
    protected override async Task<int> ExecuteAsync(CommandContext context, RunSettings settings, CancellationToken cancellationToken)
    {
        var (blueprint, errors) = ValidateCommand.LoadAndValidate(settings);
        if (errors.Count > 0)
        {
            ValidateCommand.WriteErrors(errors);
            return 1;
        }

        AnsiConsole.Write(new Rule($"[bold]DEWIT: {Markup.Escape(blueprint.Name)}[/]").RuleStyle("grey"));
        var runner = new DewitRunner();
        var startedAt = DateTimeOffset.UtcNow;
        var results = await runner.RunAsync(blueprint, cancellationToken).ConfigureAwait(false);
        var finishedAt = DateTimeOffset.UtcNow;

        foreach (var task in blueprint.Tasks)
        {
            var result = results.First(r => string.Equals(r.TaskId, task.Id, StringComparison.OrdinalIgnoreCase));
            WriteTaskResult(task, result);
        }

        WriteSummary(results);

        if (!string.IsNullOrWhiteSpace(settings.Log))
        {
            WriteLog(settings.Log, RunRecord.Create(blueprint, settings.Blueprint, startedAt, finishedAt, results));
            AnsiConsole.MarkupLine($"LOG {Markup.Escape(Path.GetFullPath(settings.Log))}");
        }

        return results.Any(result => result.Status == "failed") ? 1 : 0;
    }

    private static void WriteLog(string path, RunRecord record)
    {
        var fullPath = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }

        var json = JsonSerializer.Serialize(record, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });
        File.WriteAllText(fullPath, json);
    }

    private static void WriteTaskResult(TaskDefinition task, TaskResult result)
    {
        var color = result.Status switch
        {
            "ok" => "green",
            "changed" => "yellow",
            "skipped" => "grey",
            "failed" => "red",
            _ => "white"
        };

        var status = result.Status.ToUpperInvariant().PadRight(7);
        AnsiConsole.MarkupLine($"TASK [[{Markup.Escape(task.DisplayName)}]] [{color}]{status}[/] {Markup.Escape(result.Message)}");

        if ((task.ShowOutput || result.Status == "failed") && result.Output is IReadOnlyDictionary<string, object?> output)
        {
            WriteProcessOutput(output, "stderr");
            WriteProcessOutput(output, "stdout");
            WriteProcessOutput(output, "body");
        }
    }

    private static void WriteProcessOutput(IReadOnlyDictionary<string, object?> output, string key)
    {
        if (!output.TryGetValue(key, out var value))
        {
            return;
        }

        var text = Convert.ToString(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        AnsiConsole.MarkupLine($"  [grey]{key}:[/] {Markup.Escape(text)}");
    }

    private static void WriteSummary(IReadOnlyList<TaskResult> results)
    {
        var ok = results.Count(result => result.Status == "ok");
        var changed = results.Count(result => result.Status == "changed");
        var skipped = results.Count(result => result.Status == "skipped");
        var failed = results.Count(result => result.Status == "failed");

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"SUMMARY ok={ok} changed={changed} skipped={skipped} failed={failed}");
    }
}

internal sealed class RunSettings : BlueprintSettings
{
    [CommandOption("--log <LOG>")]
    [Description("Optional path to write a JSON run log.")]
    public string? Log { get; init; }
}
