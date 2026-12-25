// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Native;

/// <summary>One field of an application table and the type of its column.</summary>
/// <param name="name">Name in the stored rows, or null when the row itself is the value.</param>
internal sealed class ApplicationField(string? name)
{
    /// <summary>Gets the name in the stored rows, or null when the row itself is the value.</summary>
    internal string? Name { get; } = name;

    /// <summary>Gets the narrowest type that fits every value.</summary>
    internal ApplicationFieldType Type { get; private set; }

    /// <summary>Widens the type to fit another row.</summary>
    /// <param name="row">Stored row.</param>
    internal void Include(JsonElement row)
    {
        var type = TypeOf(Value(row));
        if (type is ApplicationFieldType.None || type == Type)
        {
            return;
        }

        var isMixed = Type is ApplicationFieldType.Boolean || type is ApplicationFieldType.Boolean;
        Type = isMixed && Type is not ApplicationFieldType.None ? ApplicationFieldType.Text : (ApplicationFieldType)Math.Max((int)type, (int)Type);
    }

    /// <summary>Reads the column value of a row.</summary>
    /// <param name="row">Stored row.</param>
    /// <returns>A value of the column type, or null.</returns>
    internal object? Read(JsonElement row)
    {
        var value = Value(row);
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return Type switch
        {
            ApplicationFieldType.Boolean => value.GetBoolean(),
            ApplicationFieldType.Integer => value.GetInt32(),
            ApplicationFieldType.Long => value.GetInt64(),
            ApplicationFieldType.Decimal => value.GetDecimal(),
            ApplicationFieldType.Real => value.GetDouble(),
            _ => value.ValueKind is JsonValueKind.String ? value.GetString() : value.GetRawText(),
        };
    }

    /// <summary>Reads text that differs for different values.</summary>
    /// <param name="row">Stored row.</param>
    /// <returns>The JSON text.</returns>
    internal string Key(JsonElement row)
    {
        var value = Value(row);
        return value.ValueKind is JsonValueKind.Undefined ? string.Empty : value.GetRawText();
    }

    /// <summary>Finds the narrowest type of one value.</summary>
    /// <param name="value">JSON value.</param>
    /// <returns>The type.</returns>
    private static ApplicationFieldType TypeOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => ApplicationFieldType.None,
        JsonValueKind.True or JsonValueKind.False => ApplicationFieldType.Boolean,
        JsonValueKind.Number when value.TryGetInt32(out _) => ApplicationFieldType.Integer,
        JsonValueKind.Number when value.TryGetInt64(out _) => ApplicationFieldType.Long,
        JsonValueKind.Number when value.TryGetDecimal(out _) => ApplicationFieldType.Decimal,
        JsonValueKind.Number => ApplicationFieldType.Real,
        _ => ApplicationFieldType.Text,
    };

    /// <summary>Selects the field in a row.</summary>
    /// <param name="row">Stored row.</param>
    /// <returns>The value, which can be undefined.</returns>
    private JsonElement Value(JsonElement row)
    {
        if (Name is null)
        {
            return row;
        }

        return row.ValueKind is JsonValueKind.Object && row.TryGetProperty(Name, out var value) ? value : default;
    }
}
