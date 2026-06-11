using System.Text.RegularExpressions;

namespace Dewit.Core;

public sealed class BlueprintValidator
{
    private static readonly HashSet<string> SupportedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "log",
        "delay",
        "shell",
        "process",
        "powershell",
        "rest"
    };

    public IReadOnlyList<string> Validate(Blueprint blueprint)
    {
        var errors = new List<string>();
        if (blueprint.Tasks.Count == 0)
        {
            errors.Add("Blueprint must define at least one task.");
            return errors;
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var registers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var task in blueprint.Tasks)
        {
            if (!ids.Add(task.Id))
            {
                errors.Add($"Task id '{task.Id}' is duplicated.");
            }

            if (string.IsNullOrWhiteSpace(task.Action))
            {
                errors.Add($"Task '{task.Id}' must define one action key.");
            }
            else if (!SupportedActions.Contains(task.Action))
            {
                errors.Add($"Task '{task.Id}' uses unsupported action '{task.Action}'.");
            }

            if (task.Action is "shell" && string.IsNullOrWhiteSpace(GetShellCommand(task)))
            {
                errors.Add($"Task '{task.Id}' shell action requires a command.");
            }

            if (task.Action is "process" && string.IsNullOrWhiteSpace(Convert.ToString(task.ActionValue)))
            {
                errors.Add($"Task '{task.Id}' process action requires an executable name.");
            }

            if (task.Action is "powershell" && string.IsNullOrWhiteSpace(Convert.ToString(task.ActionValue)))
            {
                errors.Add($"Task '{task.Id}' powershell action requires a script path.");
            }

            if (task.Action is "rest")
            {
                var rest = BlueprintLoader.ToStringMap(task.ActionValue);
                if (string.IsNullOrWhiteSpace(BlueprintLoader.GetString(rest, "url")) && string.IsNullOrWhiteSpace(BlueprintLoader.GetString(rest, "uri")))
                {
                    errors.Add($"Task '{task.Id}' rest action requires a url.");
                }
            }

            if (!string.IsNullOrWhiteSpace(task.Register))
            {
                if (!Regex.IsMatch(task.Register, "^[A-Za-z_][A-Za-z0-9_]*$"))
                {
                    errors.Add($"Task '{task.Id}' register name '{task.Register}' is invalid.");
                }
                else if (IsReservedRegisterName(task.Register))
                {
                    errors.Add($"Task '{task.Id}' register name '{task.Register}' is reserved.");
                }
                else if (!registers.Add(task.Register))
                {
                    errors.Add($"Register name '{task.Register}' is duplicated.");
                }
            }
        }

        foreach (var task in blueprint.Tasks)
        {
            foreach (var dependency in task.DependsOn)
            {
                if (!ids.Contains(dependency))
                {
                    errors.Add($"Task '{task.Id}' depends on unknown task '{dependency}'.");
                }
            }
        }

        return errors;
    }

    private static string? GetShellCommand(TaskDefinition task)
    {
        if (task.ActionValue is string command)
        {
            return command;
        }

        var map = BlueprintLoader.ToStringMap(task.ActionValue);
        return BlueprintLoader.GetString(map, "command");
    }

    private static bool IsReservedRegisterName(string name) => name.Equals("vars", StringComparison.OrdinalIgnoreCase)
        || name.Equals("tasks", StringComparison.OrdinalIgnoreCase)
        || name.Equals("registers", StringComparison.OrdinalIgnoreCase)
        || name.Equals("result", StringComparison.OrdinalIgnoreCase);
}
