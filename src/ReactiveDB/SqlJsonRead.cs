// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads JSON values using inspection paths.</summary>
internal static class SqlJsonRead
{
    /// <summary>Text extraction name.</summary>
    private const string TextFunction = "JSON_EXTRACT_STRING";

    /// <summary>Text extraction alias.</summary>
    private const string TextAlias = "JSON_EXTRACT_PATH_TEXT";

    /// <summary>Existence function name.</summary>
    private const string ExistsFunction = "JSON_EXISTS";

    /// <summary>Recognizes extraction functions.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool IsFunction(string name) => name is
        "JSON_EXTRACT" or "JSON_EXTRACT_PATH" or TextFunction or TextAlias or "JSON_VALUE" or ExistsFunction;

    /// <summary>Binds an extraction operator.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="document">JSON reader.</param>
    /// <param name="path">Path reader.</param>
    /// <param name="operation">Extraction operator.</param>
    /// <returns>JSON or text reader.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Func<T, object?> Arrow<T>(Func<T, object?> document, Func<T, object?> path, string operation) =>
        Bind(operation == SqlGrammar.TextArrow ? TextFunction : "JSON_EXTRACT", [document, path]);

    /// <summary>Binds extraction.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Evaluator.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 2)
        {
            throw new FormatException("JSON extraction requires two arguments.");
        }

        var type = name switch
        {
            ExistsFunction => "BOOLEAN",
            TextFunction or TextAlias => "VARCHAR",
            _ => "JSON",
        };
        var path = args[1];
        var declaration = type;
        if (path.Target is SqlLiteralReader<T> or SqlDeclaredReader<T> { Constant: System.Collections.IList })
        {
            declaration = SqlJsonWildcard.Declaration(path, type);
        }
        else if (SqlCastReader<T>.TypeOf(path.Target)?.EndsWith("[]", StringComparison.Ordinal) == true)
        {
            declaration += "[]";
        }

        return SqlDeclaredReader<T>.Bind(row => Read(name, args[0](row), path(row)), declaration);
    }

    /// <summary>Reads a document.</summary>
    /// <param name="name">Function.</param>
    /// <param name="source">Document.</param>
    /// <param name="path">Path.</param>
    /// <returns>Result.</returns>
    /// <exception cref="FormatException">Invalid JSON document.</exception>
    private static object? Read(string name, object? source, object? path)
    {
        if (source is null || path is null)
        {
            return null;
        }

        using var document = SqlJsonText.Parse(Convert.ToString(source, CultureInfo.InvariantCulture)!);
        return Select(name, document.RootElement, path);
    }

    /// <summary>Selects paths in order.</summary>
    /// <param name="name">Function.</param>
    /// <param name="root">Root.</param>
    /// <param name="path">Path.</param>
    /// <returns>Selection.</returns>
    private static object? Select(string name, JsonElement root, object path)
    {
        if (path is System.Collections.IEnumerable paths && path is not string)
        {
            var results = new List<object?>();
            foreach (var item in paths)
            {
                results.Add(item is null ? null : Select(name, root, item));
            }

            return results.ToArray();
        }

        var text = Convert.ToString(path, CultureInfo.InvariantCulture)!;
        var matches = SqlJsonWildcard.Resolve(root, text);
        if (matches is not null)
        {
            return ConvertMatches(name, matches);
        }

        var value = SqlJsonInspect.ResolvePath(root, text);
        if (name == ExistsFunction)
        {
            return value is not null;
        }

        return value is null ? null : ConvertValue(name, value.Value);
    }

    /// <summary>Converts an ordered wildcard selection.</summary>
    /// <param name="name">Function.</param>
    /// <param name="matches">Selected values.</param>
    /// <returns>SQL list.</returns>
    private static object?[] ConvertMatches(string name, List<JsonElement> matches)
    {
        var results = new object?[matches.Count];
        for (var index = 0; index < matches.Count; index++)
        {
            results[index] = name == ExistsFunction ? true : ConvertValue(name, matches[index]);
        }

        return results;
    }

    /// <summary>Converts the selected JSON value.</summary>
    /// <param name="name">Function.</param>
    /// <param name="value">Value.</param>
    /// <returns>SQL value.</returns>
    private static string? ConvertValue(string name, JsonElement value)
    {
        if (name == "JSON_VALUE" && value.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null)
        {
            return null;
        }

        if (name is TextFunction or TextAlias)
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            value.WriteTo(writer);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
