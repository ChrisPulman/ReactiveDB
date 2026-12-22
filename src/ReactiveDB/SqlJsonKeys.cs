// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>JSON object key enumeration.</summary>
internal static class SqlJsonKeys
{
    /// <summary>Maximum accepted arity.</summary>
    private const int MaximumArguments = 2;

    /// <summary>Binds key enumeration.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count is < 1 or > MaximumArguments)
        {
            throw new FormatException("JSON_KEYS requires one or two arguments.");
        }

        Func<T, object?> read = row => Evaluate(args[0](row), args.Count == MaximumArguments ? args[1](row) : "$");
        const string keys = "VARCHAR[]";
        return SqlDeclaredReader<T>.Bind(read, args.Count == 1 ? keys : SqlJsonWildcard.Declaration(args[1], keys));
    }

    /// <summary>Evaluates a document and optional scalar or list path.</summary>
    /// <param name="value">Document.</param>
    /// <param name="path">Path or paths.</param>
    /// <returns>Key lists.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    private static object?[]? Evaluate(object? value, object? path)
    {
        if (value is null || path is null)
        {
            return null;
        }

        if (value is not string json)
        {
            throw new FormatException("JSON_KEYS requires a JSON string.");
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (path is string scalar)
            {
                return Select(document.RootElement, scalar);
            }

            if (path is IEnumerable paths)
            {
                var result = new List<object?>();
                foreach (var item in paths)
                {
                    if (item is null)
                    {
                        result.Add(null);
                        continue;
                    }

                    result.Add(item is string text
                        ? Select(document.RootElement, text)
                        : throw new FormatException("JSON paths must be strings."));
                }

                return result.ToArray();
            }

            throw new FormatException("JSON path must be a string or list.");
        }
        catch (JsonException exception)
        {
            throw new FormatException("Invalid JSON document.", exception);
        }
    }

    /// <summary>Selects scalar or wildcard object keys.</summary>
    /// <param name="root">Document root.</param>
    /// <param name="path">Selection path.</param>
    /// <returns>Selected key lists.</returns>
    private static object?[]? Select(JsonElement root, string path)
    {
        var matches = SqlJsonWildcard.Resolve(root, path);
        if (matches is null)
        {
            return Keys(SqlJsonInspect.ResolvePath(root, path));
        }

        var result = new object?[matches.Count];
        for (var index = 0; index < matches.Count; index++)
        {
            result[index] = Keys(matches[index]);
        }

        return result;
    }

    /// <summary>Copies object keys in document order.</summary>
    /// <param name="element">Selected element.</param>
    /// <returns>Keys or null.</returns>
    private static object?[]? Keys(JsonElement? element)
    {
        if (element is null)
        {
            return null;
        }

        var keys = new List<object?>();
        if (element.Value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.Value.EnumerateObject())
            {
                keys.Add(property.Name);
            }
        }

        return keys.ToArray();
    }
}
