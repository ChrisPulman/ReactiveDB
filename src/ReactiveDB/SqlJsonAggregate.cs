// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Finalizes JSON aggregate text.</summary>
internal static class SqlJsonAggregate
{
    /// <summary>Wraps JSON aggregate content.</summary>
    /// <param name="expression">Aggregate expression.</param>
    /// <param name="read">Content reader.</param>
    /// <returns>Final reader.</returns>
    internal static Func<object?[], object?> Wrap(string expression, Func<object?[], object?> read)
    {
        var finish = Finalizer(expression);
        return values => finish(read(values));
    }

    /// <summary>Identifies JSON aggregates that reuse text accumulation but finalize their own document.</summary>
    /// <param name="expression">Aggregate expression.</param>
    /// <returns>Whether a JSON finalizer applies.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string expression) => expression.StartsWith("JSON_GROUP_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds a scalar JSON aggregate finalizer.</summary>
    /// <param name="expression">Aggregate expression.</param>
    /// <returns>Scalar finalizer.</returns>
    internal static Func<object?, object?> Finalizer(string expression)
    {
        if (!Supports(expression))
        {
            return static value => value;
        }

        if (expression.StartsWith("JSON_GROUP_STRUCTURE", StringComparison.OrdinalIgnoreCase))
        {
            return Structure;
        }

        var array = expression.StartsWith("JSON_GROUP_ARRAY", StringComparison.OrdinalIgnoreCase);
        var open = array ? "[" : "{";
        var close = array ? "]" : "}";
        return value => value is string text ? $"{open}{text}{close}" : null;
    }

    /// <summary>Binds serialization with one evaluation per argument.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="array">Whether to produce array elements.</param>
    /// <param name="readers">Argument readers.</param>
    /// <returns>Serialized element reader.</returns>
    /// <exception cref="FormatException">Null object key.</exception>
    internal static Func<T, object?> Reader<T>(bool array, List<Func<T, object?>> readers)
    {
        var selectors = new List<Func<object?[], object?>> { static values => values[0] };
        if (!array)
        {
            selectors.Add(static values => values[1]);
        }

        selectors[^1] = SqlDeclaredReader<object?[]>.Bind(selectors[^1], SqlCastReader<T>.TypeOf(readers[^1].Target));
        var json = SqlJsonWrite.Bind(array ? "TO_JSON" : "JSON_OBJECT", selectors)!;
        return row =>
        {
            var values = new object?[readers.Count];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = readers[index](row);
            }

            if (!array && values[0] is null)
            {
                throw new FormatException("JSON aggregate keys cannot be null.");
            }

            var text = (string?)json(values);
            return array ? text ?? "null" : text![1..^1];
        };
    }

    /// <summary>Infers the combined structure of serialized observations.</summary>
    /// <param name="value">Combined JSON observations.</param>
    /// <returns>Combined schema or null for an empty group.</returns>
    private static string? Structure(object? value)
    {
        if (value is not string text)
        {
            return null;
        }

        using var document = SqlJsonText.Parse($"[{text}]");
        return ((System.Text.Json.Nodes.JsonArray)SqlJsonSchema.Infer(document.RootElement))[0]!.ToJsonString();
    }
}
