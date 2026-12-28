// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Prebinds JSON shapes once per COPY statement and retains only selected fields.</summary>
internal sealed class SqlCopyJsonInput
{
    /// <summary>Shared decoder for destinations that accept a raw JSON document.</summary>
    private static readonly Func<JsonElement, object?> TextReader = Scalar;

    /// <summary>Shared decoder for typed scalar destinations.</summary>
    private static readonly Func<JsonElement, object?> ValueReader = ReadValue;

    /// <summary>Target names matched independently of input order.</summary>
    private readonly Dictionary<string, int> _positions;

    /// <summary>Reusable element slots owned by a single file scan cursor.</summary>
    private readonly JsonElement[] _values;

    /// <summary>Target readers indexed by projection ordinal.</summary>
    private readonly Func<JsonElement, object?>[] _readers;

    /// <summary>Initializes a new instance of the <see cref="SqlCopyJsonInput"/> class.</summary>
    /// <param name="targets">Projected fields.</param>
    /// <param name="columns">Destination schema.</param>
    internal SqlCopyJsonInput(string[] targets, SqlColumn[] columns)
    {
#if NET11_0_OR_GREATER
        _positions = [with(targets.Length, StringComparer.OrdinalIgnoreCase)];
#else
        _positions = new(targets.Length, StringComparer.OrdinalIgnoreCase);
#endif
        _values = new JsonElement[targets.Length];
        _readers = new Func<JsonElement, object?>[targets.Length];
        for (var index = 0; index < targets.Length; index++)
        {
            _positions.Add(targets[index], index);
            _readers[index] = TextReader;
        }

        foreach (var column in columns)
        {
            if (_positions.TryGetValue(SqlQuotedNames.Decode(column.Name), out var index))
            {
                _readers[index] = Bind(column.TypeName);
            }
        }
    }

    /// <summary>Builds a nullable decoder for a validated destination declaration.</summary>
    /// <param name="type">SQL declaration.</param>
    /// <returns>Raw values for normal column conversion and constraint checks.</returns>
    internal static Func<JsonElement, object?> Bind(string type)
    {
        type = SqlNamedType.Physical(type.Trim());
        Func<JsonElement, object?> read;
        if (type.EndsWith(']') || type.StartsWith("TUPLE", StringComparison.OrdinalIgnoreCase))
        {
            read = SqlCopyJsonArray.Bind(type);
        }
        else if (SqlSetStruct.IsStruct(type) || type.StartsWith("UNION", StringComparison.OrdinalIgnoreCase))
        {
            read = SqlCopyJsonObject.Bind(type);
        }
        else if (SqlSetMap.IsMap(type))
        {
            read = SqlCopyJsonMap.Bind(type);
        }
        else
        {
            var name = SqlTypeInfo.Describe(type).Name!;
            return name is "JSON" or "VARIANT" || name.StartsWith("VARCHAR", StringComparison.Ordinal) ? TextReader : ValueReader;
        }

        return value => value.ValueKind == JsonValueKind.Null ? null : read(value);
    }

    /// <summary>Decodes a record while its source document is alive.</summary>
    /// <param name="text">One complete record.</param>
    /// <returns>Detached target values with the last occurrence of each name.</returns>
    /// <exception cref="JsonException">Input is not an object.</exception>
    internal Dictionary<string, object?> Read(string text)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Expected object at input:$.");
        }

        Array.Clear(_values);
        foreach (var item in document.RootElement.EnumerateObject())
        {
            if (_positions.TryGetValue(item.Name, out var index))
            {
                _values[index] = item.Value;
            }
        }

        var row = new Dictionary<string, object?>(_positions.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, index) in _positions)
        {
            var value = _values[index];
            row.Add(name, value.ValueKind == JsonValueKind.Undefined ? null : _readers[index](value));
        }

        return row;
    }

    /// <summary>Rejects a nested container before losing its location in a typed scalar field.</summary>
    /// <param name="value">Input field.</param>
    /// <returns>Scalar for the destination converter.</returns>
    /// <exception cref="FormatException">A container was supplied for a scalar.</exception>
    private static object? ReadValue(JsonElement value) =>
        value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
            ? throw SqlConversionPath.Shape("Expected a scalar JSON value.")
            : Number(value);

    /// <summary>Keeps the sign of a negative zero, which an integer cannot hold.</summary>
    /// <param name="value">Scalar input field.</param>
    /// <returns>Scalar for the destination converter.</returns>
    private static object? Number(JsonElement value)
    {
        var scalar = Scalar(value);
        return scalar is 0L && JsonMarshal.GetRawUtf8Value(value)[0] == (byte)'-' ? -0D : scalar;
    }

    /// <summary>Preserves large numeric lexemes and nested text without a floating point conversion.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Detached scalar or raw JSON.</returns>
    private static object? Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        _ => value.GetRawText(),
    };
}
