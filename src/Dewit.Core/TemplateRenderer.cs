using Scriban;

namespace Dewit.Core;

internal static class TemplateRenderer
{
    public static object? RenderValue(object? value, Dictionary<string, object?> context) => value switch
    {
        string text => RenderString(text, context),
        IReadOnlyDictionary<string, object?> map => map.ToDictionary(pair => pair.Key, pair => RenderValue(pair.Value, context), StringComparer.OrdinalIgnoreCase),
        IEnumerable<object?> sequence => sequence.Select(item => RenderValue(item, context)).ToList(),
        _ => value
    };

    public static IReadOnlyDictionary<string, object?> RenderMap(IReadOnlyDictionary<string, object?> map, Dictionary<string, object?> context) =>
        map.ToDictionary(pair => pair.Key, pair => RenderValue(pair.Value, context), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> RenderList(IReadOnlyList<string> values, Dictionary<string, object?> context) =>
        values.Select(value => RenderString(value, context)).ToList();

    private static string RenderString(string text, Dictionary<string, object?> context)
    {
        if (!text.Contains("{{", StringComparison.Ordinal))
        {
            return text;
        }

        var template = Template.Parse(text);
        if (template.HasErrors)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, template.Messages.Select(message => message.Message)));
        }

        return template.Render(context, member => member.Name);
    }
}
