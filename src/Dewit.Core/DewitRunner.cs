using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dewit.Core;

public sealed class DewitRunner
{
    private readonly HttpClient _httpClient;

    public DewitRunner()
        : this(new HttpClient())
    {
    }

    public DewitRunner(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<TaskResult>> RunAsync(Blueprint blueprint, CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<string, TaskResult>(StringComparer.OrdinalIgnoreCase);
        var registers = new Dictionary<string, TaskResult>(StringComparer.OrdinalIgnoreCase);
        var ordered = new List<TaskResult>();

        foreach (var task in blueprint.Tasks)
        {
            var failedDependency = task.DependsOn.FirstOrDefault(dependency =>
                !results.TryGetValue(dependency, out var result) || !result.IsSuccess);

            if (failedDependency is not null)
            {
                var skipped = TaskResult.Skipped(task.Id, $"Dependency '{failedDependency}' did not complete successfully.");
                results[task.Id] = skipped;
                ordered.Add(skipped);
                continue;
            }

            var renderedTask = RenderTask(task, BuildTemplateContext(blueprint, results, registers));
            var result = await RunTaskWithRetriesAsync(blueprint, renderedTask, BuildTemplateContext(blueprint, results, registers), cancellationToken).ConfigureAwait(false);
            result = ApplyConditions(renderedTask, result, BuildTemplateContext(blueprint, results, registers));
            results[task.Id] = result;
            if (!string.IsNullOrWhiteSpace(task.Register))
            {
                registers[task.Register] = result;
            }

            ordered.Add(result);
        }

        return ordered;
    }

    private static TaskDefinition RenderTask(TaskDefinition task, Dictionary<string, object?> context) => new()
    {
        Id = task.Id,
        Name = Convert.ToString(TemplateRenderer.RenderValue(task.Name, context)) ?? string.Empty,
        DependsOn = task.DependsOn,
        Action = task.Action,
        ActionValue = TemplateRenderer.RenderValue(task.ActionValue, context),
        With = TemplateRenderer.RenderMap(task.With, context),
        Args = TemplateRenderer.RenderList(task.Args, context),
        Register = task.Register,
        FailedWhen = task.FailedWhen,
        ChangedWhen = task.ChangedWhen,
        Timeout = Convert.ToString(TemplateRenderer.RenderValue(task.Timeout, context)) ?? string.Empty,
        Retries = task.Retries,
        Delay = Convert.ToString(TemplateRenderer.RenderValue(task.Delay, context)) ?? string.Empty,
        Until = task.Until,
        ShowOutput = task.ShowOutput
    };

    private static Dictionary<string, object?> BuildTemplateContext(
        Blueprint blueprint,
        IReadOnlyDictionary<string, TaskResult> results,
        IReadOnlyDictionary<string, TaskResult> registers)
    {
        var context = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in blueprint.Vars)
        {
            context[pair.Key] = pair.Value;
        }

        context["vars"] = new Dictionary<string, object?>(blueprint.Vars, StringComparer.OrdinalIgnoreCase);
        context["tasks"] = results.ToDictionary(pair => pair.Key, pair => (object?)ToTemplateTaskResult(pair.Value), StringComparer.OrdinalIgnoreCase);
        context["registers"] = registers.ToDictionary(pair => pair.Key, pair => (object?)ToTemplateTaskResult(pair.Value), StringComparer.OrdinalIgnoreCase);
        return context;
    }

    private static TaskResult ApplyConditions(TaskDefinition task, TaskResult result, Dictionary<string, object?> context)
    {
        context["result"] = ToTemplateTaskResult(result);
        if (!string.IsNullOrWhiteSpace(task.FailedWhen) && ConditionEvaluator.Evaluate(task.FailedWhen, context))
        {
            return TaskResult.Failed(task.Id, $"failedWhen condition evaluated to true: {task.FailedWhen}", result.Output, result.Duration);
        }

        if (!result.IsSuccess || string.IsNullOrWhiteSpace(task.ChangedWhen))
        {
            return result;
        }

        var changed = ConditionEvaluator.Evaluate(task.ChangedWhen, context);
        return changed
            ? TaskResult.ChangedResult(task.Id, result.Message, result.Output, result.Duration)
            : TaskResult.Ok(task.Id, result.Message, result.Output, result.Duration);
    }

    private static Dictionary<string, object?> ToTemplateTaskResult(TaskResult result)
    {
        var task = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["status"] = result.Status,
            ["changed"] = result.Changed,
            ["message"] = result.Message,
            ["output"] = result.Output
        };

        if (result.Output is IReadOnlyDictionary<string, object?> output)
        {
            if (output.TryGetValue("stdout", out var stdout))
            {
                task["stdout"] = stdout;
            }

            if (output.TryGetValue("stderr", out var stderr))
            {
                task["stderr"] = stderr;
            }

            if (output.TryGetValue("exitCode", out var exitCode))
            {
                task["exitCode"] = exitCode;
            }

            if (output.TryGetValue("statusCode", out var statusCode))
            {
                task["statusCode"] = statusCode;
            }

            if (output.TryGetValue("body", out var body))
            {
                task["body"] = body;
            }
        }

        return task;
    }

    private async Task<TaskResult> RunTaskAsync(Blueprint blueprint, TaskDefinition task, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var result = task.Action.ToLowerInvariant() switch
            {
                "log" => TaskResult.Ok(task.Id, Convert.ToString(task.ActionValue) ?? string.Empty),
                "delay" => await RunDelayAsync(task, cancellationToken).ConfigureAwait(false),
                "shell" => await RunShellAsync(task, cancellationToken).ConfigureAwait(false),
                "process" => await RunProcessAsync(task, cancellationToken).ConfigureAwait(false),
                "powershell" => await RunPowerShellAsync(blueprint, task, cancellationToken).ConfigureAwait(false),
                "rest" => await RunRestAsync(task, cancellationToken).ConfigureAwait(false),
                _ => TaskResult.Failed(task.Id, $"Unsupported action '{task.Action}'.")
            };

            stopwatch.Stop();
            return result.WithDuration(stopwatch.Elapsed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return TaskResult.Failed(task.Id, ex.Message, duration: stopwatch.Elapsed);
        }
    }

    private async Task<TaskResult> RunTaskWithRetriesAsync(
        Blueprint blueprint,
        TaskDefinition task,
        Dictionary<string, object?> baseContext,
        CancellationToken cancellationToken)
    {
        var attempts = Math.Max(1, task.Retries);
        var retryDelay = string.IsNullOrWhiteSpace(task.Delay) ? TimeSpan.Zero : DurationParser.Parse(task.Delay);
        TaskResult? lastResult = null;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            lastResult = await RunTaskAttemptAsync(blueprint, task, cancellationToken).ConfigureAwait(false);
            var attemptContext = new Dictionary<string, object?>(baseContext, StringComparer.OrdinalIgnoreCase)
            {
                ["result"] = ToTemplateTaskResult(lastResult)
            };

            var untilMet = string.IsNullOrWhiteSpace(task.Until) || ConditionEvaluator.Evaluate(task.Until, attemptContext);
            if (lastResult.IsSuccess && untilMet)
            {
                return lastResult.WithAttempts(attempt);
            }

            if (attempt < attempts && retryDelay > TimeSpan.Zero)
            {
                await Task.Delay(retryDelay, cancellationToken).ConfigureAwait(false);
            }
        }

        lastResult ??= TaskResult.Failed(task.Id, "Task did not run.");
        if (!string.IsNullOrWhiteSpace(task.Until) && lastResult.IsSuccess)
        {
            lastResult = TaskResult.Failed(task.Id, $"until condition was not met after {attempts} attempt(s): {task.Until}", lastResult.Output, lastResult.Duration);
        }

        return lastResult.WithAttempts(attempts);
    }

    private async Task<TaskResult> RunTaskAttemptAsync(Blueprint blueprint, TaskDefinition task, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(task.Timeout))
        {
            return await RunTaskAsync(blueprint, task, cancellationToken).ConfigureAwait(false);
        }

        var timeout = DurationParser.Parse(task.Timeout);
        if (timeout <= TimeSpan.Zero)
        {
            return await RunTaskAsync(blueprint, task, cancellationToken).ConfigureAwait(false);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        try
        {
            return await RunTaskAsync(blueprint, task, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TaskResult.Failed(task.Id, $"Task timed out after {timeout}.");
        }
    }

    private static async Task<TaskResult> RunDelayAsync(TaskDefinition task, CancellationToken cancellationToken)
    {
        var delay = DurationParser.Parse(Convert.ToString(task.ActionValue) ?? "0s");
        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        return TaskResult.Ok(task.Id, $"Waited {delay}.");
    }

    private static async Task<TaskResult> RunShellAsync(TaskDefinition task, CancellationToken cancellationToken)
    {
        var command = Convert.ToString(task.ActionValue) ?? string.Empty;
        var shell = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
        var shellArgs = OperatingSystem.IsWindows() ? new[] { "/c", command } : ["-c", command];
        return await RunProcessCoreAsync(task.Id, shell, shellArgs, changed: true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<TaskResult> RunProcessAsync(TaskDefinition task, CancellationToken cancellationToken)
    {
        var file = Convert.ToString(task.ActionValue) ?? string.Empty;
        return await RunProcessCoreAsync(task.Id, file, task.Args, changed: true, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<TaskResult> RunPowerShellAsync(Blueprint blueprint, TaskDefinition task, CancellationToken cancellationToken)
    {
        var script = Convert.ToString(task.ActionValue) ?? string.Empty;
        if (!Path.IsPathRooted(script))
        {
            script = Path.Combine(blueprint.BasePath, script);
        }

        var command = $"& {ToPowerShellLiteral(script)}";
        foreach (var pair in task.With)
        {
            if (!Regex.IsMatch(pair.Key, "^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new InvalidOperationException($"PowerShell parameter name '{pair.Key}' is invalid.");
            }

            command += $" -{pair.Key} {ToPowerShellLiteral(pair.Value)}";
        }

        return await RunProcessCoreAsync(task.Id, "pwsh", ["-NoProfile", "-Command", command], changed: false, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TaskResult> RunRestAsync(TaskDefinition task, CancellationToken cancellationToken)
    {
        var config = BlueprintLoader.ToStringMap(task.ActionValue);
        var method = BlueprintLoader.GetString(config, "method") ?? "GET";
        var url = BlueprintLoader.GetString(config, "url") ?? BlueprintLoader.GetString(config, "uri");
        if (string.IsNullOrWhiteSpace(url))
        {
            return TaskResult.Failed(task.Id, "REST task requires a url.");
        }

        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        foreach (var pair in BlueprintLoader.ToStringMap(BlueprintLoader.GetValue(config, "headers")))
        {
            var headerValue = Convert.ToString(pair.Value) ?? string.Empty;
            if (!request.Headers.TryAddWithoutValidation(pair.Key, headerValue))
            {
                request.Content ??= new StringContent(string.Empty);
                request.Content.Headers.TryAddWithoutValidation(pair.Key, headerValue);
            }
        }

        var form = BlueprintLoader.ToStringMap(BlueprintLoader.GetValue(config, "form"));
        if (form.Count > 0)
        {
            request.Content = new FormUrlEncodedContent(form.ToDictionary(pair => pair.Key, pair => Convert.ToString(pair.Value) ?? string.Empty));
        }
        else if (BlueprintLoader.GetValue(config, "body") is { } body)
        {
            var bodyText = body is string text ? text : JsonSerializer.Serialize(body);
            request.Content = new StringContent(bodyText, Encoding.UTF8, "application/json");
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var output = new Dictionary<string, object?>
        {
            ["statusCode"] = (int)response.StatusCode,
            ["reasonPhrase"] = response.ReasonPhrase,
            ["body"] = responseBody,
            ["headers"] = response.Headers.Concat(response.Content.Headers).ToDictionary(header => header.Key, header => string.Join(", ", header.Value))
        };

        var changed = method.ToUpperInvariant() is not ("GET" or "HEAD" or "OPTIONS");
        var message = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd();
        if (response.IsSuccessStatusCode)
        {
            return changed
                ? TaskResult.ChangedResult(task.Id, message, output)
                : TaskResult.Ok(task.Id, message, output);
        }

        return TaskResult.Failed(task.Id, message, output);
    }

    private static async Task<TaskResult> RunProcessCoreAsync(string taskId, string file, IEnumerable<string> args, bool changed, CancellationToken cancellationToken)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = file,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.Start();
        string stdout;
        string stderr;
        try
        {
            stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            stderr = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            throw;
        }

        var output = new Dictionary<string, object?>
        {
            ["exitCode"] = process.ExitCode,
            ["stdout"] = stdout.TrimEnd(),
            ["stderr"] = stderr.TrimEnd()
        };

        if (process.ExitCode == 0)
        {
            return changed
                ? TaskResult.ChangedResult(taskId, "Command exited with code 0.", output)
                : TaskResult.Ok(taskId, "Command exited with code 0.", output);
        }

        return TaskResult.Failed(taskId, $"Command exited with code {process.ExitCode}.", output);
    }

    private static string ToPowerShellLiteral(object? value) => value switch
    {
        null => "$null",
        bool boolValue => boolValue ? "$true" : "$false",
        string text when bool.TryParse(text, out var boolValue) => boolValue ? "$true" : "$false",
        int or long or short or byte or double or float or decimal => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "$null",
        _ => $"'{(Convert.ToString(value) ?? string.Empty).Replace("'", "''")}'"
    };
}

file static class TaskResultExtensions
{
    public static TaskResult WithDuration(this TaskResult result, TimeSpan duration) => new()
    {
        TaskId = result.TaskId,
        Status = result.Status,
        Changed = result.Changed,
        Message = result.Message,
        Output = result.Output,
        Duration = duration,
        Attempts = result.Attempts
    };
}
