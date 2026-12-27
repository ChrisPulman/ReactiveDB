// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Reads the answers of a database link, which are at most 1 MiB long.</summary>
internal static class LinkResponse
{
    /// <summary>Reads the outcome of an operation.</summary>
    /// <param name="operation">Operation name.</param>
    /// <param name="response">JSON rows, or the number of changed rows.</param>
    /// <param name="columns">Columns with their types, empty when they are not known.</param>
    /// <param name="cancellationToken">Stops reading rows.</param>
    /// <returns>The outcome.</returns>
    internal static StatementResult Read(string operation, byte[] response, IReadOnlyList<SharedColumn> columns, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(response);
        if (document.RootElement.ValueKind is not JsonValueKind.Array)
        {
            return new(operation, null, document.RootElement.GetInt64());
        }

        var types = new Dictionary<string, string>();
        foreach (var column in columns)
        {
            types[column.Name] = column.Type;
        }

        var rows = Rows(document.RootElement, types);
        var result = ResultSet.FromNamed(rows.ToAsyncEnumerable(), cancellationToken);
        if (rows.Count == 0)
        {
            // Without rows, only the server knows the names.
            result.Columns.Set([.. types.Keys]);
        }

        return new(operation, result, 0);
    }

    /// <summary>Reads the list of operations.</summary>
    /// <param name="response">JSON rows with the columns name, kind and description.</param>
    /// <returns>Operations in the order of the server.</returns>
    internal static LinkOperation[] Operations(byte[] response)
    {
        using var document = JsonDocument.Parse(response);
        var rows = Rows(document.RootElement, []);
        var operations = new List<LinkOperation>(rows.Count);
        foreach (var row in rows)
        {
            if (row.GetValueOrDefault("name") is string name)
            {
                operations.Add(new(name, row.GetValueOrDefault("kind") is "command", row.GetValueOrDefault("description") as string)
                {
                    Rows = row.GetValueOrDefault("rows") as long?,
                    SupportsSnapshots = row.GetValueOrDefault("snapshots") is true,
                    Columns = LinkColumns.Read(row.GetValueOrDefault("columns") as string),
                });
            }
        }

        return [.. operations];
    }

    /// <summary>Reads rows.</summary>
    /// <param name="array">JSON array of objects.</param>
    /// <param name="types">SQL types by column name.</param>
    /// <returns>Named values.</returns>
    private static List<IReadOnlyDictionary<string, object?>> Rows(JsonElement array, Dictionary<string, string> types)
    {
        var rows = new List<IReadOnlyDictionary<string, object?>>(array.GetArrayLength());
        foreach (var row in array.EnumerateArray())
        {
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var property in row.EnumerateObject())
            {
                values[property.Name] = LinkColumns.Restore(Value(property.Value), types.GetValueOrDefault(property.Name));
            }

            rows.Add(values);
        }

        return rows;
    }

    /// <summary>Converts a JSON value.</summary>
    /// <param name="value">Response value.</param>
    /// <returns>A scalar, or the JSON text of a nested value.</returns>
    private static object? Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => Number(value),
        _ => value.GetRawText(),
    };

    /// <summary>Selects the most precise numeric type.</summary>
    /// <param name="value">JSON number.</param>
    /// <returns>An integer, decimal or floating-point value.</returns>
    private static object Number(JsonElement value)
    {
        if (value.TryGetInt64(out var integer))
        {
            return integer;
        }

        return value.TryGetDecimal(out var number) ? number : value.GetDouble();
    }
}
