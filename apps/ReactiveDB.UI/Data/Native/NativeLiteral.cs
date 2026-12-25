// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Writes lists, structures and maps as SQL, because parameters cannot hold them.</summary>
internal static class NativeLiteral
{
    /// <summary>SQL for a missing value.</summary>
    private const string Null = "NULL";

    /// <summary>Text between a name and its value.</summary>
    private const string Colon = ": ";

    /// <summary>Appends one value.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Value.</param>
    internal static void Append(StringBuilder output, object? value)
    {
        switch (RowShape.Normalize(value))
        {
            case JsonElement element:
            {
                AppendJson(output, element);
                break;
            }

            case IEnumerable<KeyValuePair<string, object?>> fields:
            {
                AppendAll(output, "{", '}', fields, static (target, field) =>
                {
                    _ = target.Append(SqlName.Literal(field.Key)).Append(Colon);
                    Append(target, field.Value);
                });
                break;
            }

            case IEnumerable<KeyValuePair<object, object?>> entries:
            {
                AppendAll(output, "MAP {", '}', entries, static (target, entry) =>
                {
                    Append(target, entry.Key);
                    _ = target.Append(Colon);
                    Append(target, entry.Value);
                });
                break;
            }

            case IEnumerable<object?> items:
            {
                AppendAll(output, "[", ']', items, Append);
                break;
            }

            case var scalar:
            {
                AppendScalar(output, scalar);
                break;
            }
        }
    }

    /// <summary>Appends one value together with its type, for places where no declared type converts it.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Value.</param>
    internal static void AppendTyped(StringBuilder output, object? value)
    {
        var type = value switch
        {
            DateOnly => "DATE",
            TimeOnly => "TIME",
            DateTime => "TIMESTAMP",
            DateTimeOffset => "TIMESTAMPTZ",
            Guid => "UUID",
            _ => null,
        };
        if (type is null)
        {
            Append(output, value);
            return;
        }

        _ = output.Append("CAST(");
        Append(output, value);
        _ = output.Append(" AS ").Append(type).Append(')');
    }

    /// <summary>Appends a single value.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Value.</param>
    private static void AppendScalar(StringBuilder output, object? value) => _ = value switch
    {
        null => output.Append(Null),
        Half or Int128 or UInt128 or (IConvertible and not (string or DateTime)) => output.Append(CellText.Format(value)),
        byte[] bytes => output.Append(CultureInfo.InvariantCulture, $"unhex('{Convert.ToHexString(bytes)}')"),

        // The declared type converts dates, times and identifiers from text.
        _ => output.Append(SqlName.Literal(NativeValue.Text(value))),
    };

    /// <summary>Appends one JSON value.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="element">JSON value.</param>
    private static void AppendJson(StringBuilder output, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
            {
                AppendAll(output, "[", ']', element.EnumerateArray(), AppendJson);
                break;
            }

            case JsonValueKind.Object:
            {
                AppendAll(output, "{", '}', element.EnumerateObject(), static (target, property) =>
                {
                    _ = target.Append(SqlName.Literal(property.Name)).Append(Colon);
                    AppendJson(target, property.Value);
                });
                break;
            }

            case JsonValueKind.String:
            {
                _ = output.Append(SqlName.Literal(element.GetString()!));
                break;
            }

            default:
            {
                _ = output.Append(element.ValueKind is JsonValueKind.Null ? Null : element.GetRawText());
                break;
            }
        }
    }

    /// <summary>Appends items between an opening and a closing text.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="output">Destination.</param>
    /// <param name="opening">Opening text.</param>
    /// <param name="closing">Closing text.</param>
    /// <param name="items">Items.</param>
    /// <param name="append">Appends one item.</param>
    private static void AppendAll<T>(StringBuilder output, string opening, char closing, IEnumerable<T> items, Action<StringBuilder, T> append)
    {
        _ = output.Append(opening);
        var separator = string.Empty;
        foreach (var item in items)
        {
            _ = output.Append(separator);
            append(output, item);
            separator = ", ";
        }

        _ = output.Append(closing);
    }
}
