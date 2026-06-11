using YamlDotNet.Serialization;

namespace Dewit.Core;

public sealed class BlueprintLoader
{
    private static readonly string[] ActionKeys = ["log", "delay", "shell", "process", "powershell", "rest", "assert", "uses"];

    public Blueprint Load(string path, BlueprintLoadOptions? options = null)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Blueprint file was not found.", path);
        }

        var raw = File.ReadAllText(path);
        var initial = ReadYamlMap(raw);
        var vars = ToStringMap(GetValue(initial, "vars"));

        if (!string.IsNullOrWhiteSpace(options?.ParamsPath))
        {
            if (!File.Exists(options.ParamsPath))
            {
                throw new FileNotFoundException("Params file was not found.", options.ParamsPath);
            }

            foreach (var pair in ReadYamlMap(File.ReadAllText(options.ParamsPath)))
            {
                vars[pair.Key] = pair.Value;
            }
        }

        var root = ReadYamlMap(raw);

        return new Blueprint
        {
            Name = GetString(root, "name") ?? Path.GetFileNameWithoutExtension(path),
            BasePath = Path.GetDirectoryName(Path.GetFullPath(path)) ?? Directory.GetCurrentDirectory(),
            Vars = vars,
            Tasks = ParseTasks(GetValue(root, "tasks"))
        };
    }

    private static IReadOnlyList<TaskDefinition> ParseTasks(object? value)
    {
        if (value is not IEnumerable<object> sequence)
        {
            return [];
        }

        var tasks = new List<TaskDefinition>();
        foreach (var item in sequence)
        {
            var map = ToStringMap(item);
            var id = GetString(map, "id");
            if (string.IsNullOrWhiteSpace(id))
            {
                id = $"task{tasks.Count + 1}";
            }

            var action = GetActionKey(map);
            var with = ToStringMap(GetValue(map, "with"));
            var args = ToStringList(GetValue(map, "args"));

            tasks.Add(new TaskDefinition
            {
                Id = id,
                Name = GetString(map, "name") ?? string.Empty,
                DependsOn = ToStringList(GetValue(map, "dependsOn")),
                Action = action ?? string.Empty,
                ActionValue = action is null ? null : map[action],
                With = with,
                Args = args,
                Register = GetString(map, "register") ?? string.Empty,
                FailedWhen = GetString(map, "failedWhen") ?? string.Empty,
                ChangedWhen = GetString(map, "changedWhen") ?? string.Empty,
                Timeout = GetString(map, "timeout") ?? string.Empty,
                Retries = ParseInt(GetValue(map, "retries"), 1),
                Delay = action == "delay" ? string.Empty : GetString(map, "delay") ?? string.Empty,
                Until = GetString(map, "until") ?? string.Empty,
                ShowOutput = ParseBool(GetValue(map, "showOutput"))
            });
        }

        return tasks;
    }

    private static string? GetActionKey(IReadOnlyDictionary<string, object?> map)
    {
        var actions = ActionKeys.Where(map.ContainsKey).ToList();
        if (actions.Count <= 1)
        {
            return actions.FirstOrDefault();
        }

        return actions.FirstOrDefault(action => action != "delay") ?? actions[0];
    }

    private static int ParseInt(object? value, int defaultValue) =>
        int.TryParse(Convert.ToString(value), out var result) ? result : defaultValue;

    private static bool ParseBool(object? value) =>
        bool.TryParse(Convert.ToString(value), out var result) && result;

    private static Dictionary<string, object?> ReadYamlMap(string yaml)
    {
        var deserializer = new DeserializerBuilder().Build();
        var result = deserializer.Deserialize<object>(yaml);
        return ToStringMap(result);
    }

    public static Dictionary<string, object?> ToStringMap(object? value)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (value is IDictionary<string, object?> stringMap)
        {
            foreach (var pair in stringMap)
            {
                result[pair.Key] = Normalize(pair.Value);
            }

            return result;
        }

        if (value is IDictionary<object, object?> objectMap)
        {
            foreach (var pair in objectMap)
            {
                result[Convert.ToString(pair.Key) ?? string.Empty] = Normalize(pair.Value);
            }
        }

        return result;
    }

    public static IReadOnlyList<string> ToStringList(object? value)
    {
        if (value is null)
        {
            return [];
        }

        if (value is string text)
        {
            return [text];
        }

        if (value is IEnumerable<object> sequence)
        {
            return sequence.Select(item => Convert.ToString(item) ?? string.Empty).Where(item => item.Length > 0).ToList();
        }

        return [Convert.ToString(value) ?? string.Empty];
    }

    public static object? GetValue(IReadOnlyDictionary<string, object?> map, string key) =>
        map.TryGetValue(key, out var value) ? value : null;

    public static string? GetString(IReadOnlyDictionary<string, object?> map, string key) =>
        Convert.ToString(GetValue(map, key));

    private static object? Normalize(object? value)
    {
        if (value is IDictionary<object, object?> objectMap)
        {
            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in objectMap)
            {
                result[Convert.ToString(pair.Key) ?? string.Empty] = Normalize(pair.Value);
            }

            return result;
        }

        if (value is IEnumerable<object> sequence)
        {
            return sequence.Select(Normalize).ToList();
        }

        return value;
    }
}
