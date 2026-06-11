using System.Globalization;

namespace Dewit.Core;

internal static class ConditionEvaluator
{
    public static bool Evaluate(string expression, IReadOnlyDictionary<string, object?> context)
    {
        expression = expression.Trim();
        if (expression.Length == 0)
        {
            return false;
        }

        if (bool.TryParse(expression, out var boolValue))
        {
            return boolValue;
        }

        if (expression.StartsWith('!'))
        {
            return !Evaluate(expression[1..], context);
        }

        if (TryEvaluateFunction(expression, context, out var functionResult))
        {
            return functionResult;
        }

        if (TryEvaluateComparison(expression, context, out var comparisonResult))
        {
            return comparisonResult;
        }

        return ToBoolean(ResolveValue(expression, context));
    }

    private static bool TryEvaluateFunction(string expression, IReadOnlyDictionary<string, object?> context, out bool result)
    {
        result = false;
        var openParen = expression.IndexOf('(');
        if (openParen <= 0 || !expression.EndsWith(')'))
        {
            return false;
        }

        var name = expression[..openParen].Trim();
        var args = SplitArguments(expression[(openParen + 1)..^1]);
        if (args.Count == 0)
        {
            return false;
        }

        result = name switch
        {
            "contains" when args.Count == 2 => Convert.ToString(ResolveValue(args[0], context))?.Contains(Convert.ToString(ResolveValue(args[1], context)) ?? string.Empty, StringComparison.Ordinal) == true,
            "startsWith" when args.Count == 2 => Convert.ToString(ResolveValue(args[0], context))?.StartsWith(Convert.ToString(ResolveValue(args[1], context)) ?? string.Empty, StringComparison.Ordinal) == true,
            "endsWith" when args.Count == 2 => Convert.ToString(ResolveValue(args[0], context))?.EndsWith(Convert.ToString(ResolveValue(args[1], context)) ?? string.Empty, StringComparison.Ordinal) == true,
            "empty" when args.Count == 1 => string.IsNullOrEmpty(Convert.ToString(ResolveValue(args[0], context))),
            _ => false
        };

        return name is "contains" or "startsWith" or "endsWith" or "empty";
    }

    private static bool TryEvaluateComparison(string expression, IReadOnlyDictionary<string, object?> context, out bool result)
    {
        result = false;
        foreach (var op in new[] { "==", "!=" })
        {
            var index = expression.IndexOf(op, StringComparison.Ordinal);
            if (index < 0)
            {
                continue;
            }

            var left = ResolveValue(expression[..index], context);
            var right = ResolveValue(expression[(index + op.Length)..], context);
            var equal = ValuesEqual(left, right);
            result = op == "==" ? equal : !equal;
            return true;
        }

        return false;
    }

    private static object? ResolveValue(string expression, IReadOnlyDictionary<string, object?> context)
    {
        expression = expression.Trim();
        if ((expression.StartsWith('\'') && expression.EndsWith('\'')) || (expression.StartsWith('"') && expression.EndsWith('"')))
        {
            return expression[1..^1];
        }

        if (bool.TryParse(expression, out var boolValue))
        {
            return boolValue;
        }

        if (string.Equals(expression, "null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (decimal.TryParse(expression, NumberStyles.Any, CultureInfo.InvariantCulture, out var decimalValue))
        {
            return decimalValue;
        }

        return ResolvePath(expression, context);
    }

    private static object? ResolvePath(string path, object? current)
    {
        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (current is IReadOnlyDictionary<string, object?> readOnlyDictionary && readOnlyDictionary.TryGetValue(part, out var readOnlyValue))
            {
                current = readOnlyValue;
            }
            else if (current is IDictionary<string, object?> dictionary && dictionary.TryGetValue(part, out var value))
            {
                current = value;
            }
            else
            {
                return null;
            }
        }

        return current;
    }

    private static List<string> SplitArguments(string args)
    {
        var result = new List<string>();
        var start = 0;
        var quote = '\0';
        for (var i = 0; i < args.Length; i++)
        {
            if ((args[i] == '\'' || args[i] == '"') && quote == '\0')
            {
                quote = args[i];
            }
            else if (args[i] == quote)
            {
                quote = '\0';
            }
            else if (args[i] == ',' && quote == '\0')
            {
                result.Add(args[start..i].Trim());
                start = i + 1;
            }
        }

        result.Add(args[start..].Trim());
        return result;
    }

    private static bool ValuesEqual(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (decimal.TryParse(Convert.ToString(left), NumberStyles.Any, CultureInfo.InvariantCulture, out var leftNumber)
            && decimal.TryParse(Convert.ToString(right), NumberStyles.Any, CultureInfo.InvariantCulture, out var rightNumber))
        {
            return leftNumber == rightNumber;
        }

        return string.Equals(Convert.ToString(left), Convert.ToString(right), StringComparison.Ordinal);
    }

    private static bool ToBoolean(object? value) => value switch
    {
        null => false,
        bool boolValue => boolValue,
        string text => !string.IsNullOrEmpty(text),
        _ => true
    };
}
