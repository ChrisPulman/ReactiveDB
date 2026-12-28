// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Writes SQL values as JSON without reflection.</summary>
internal static class SqlJsonWrite
{
    /// <summary>Object constructor name.</summary>
    private const string ObjectFunction = "JSON_OBJECT";

    /// <summary>Array constructor name.</summary>
    private const string ArrayFunction = "JSON_ARRAY";

    /// <summary>Number of values per object field.</summary>
    private const int PairSize = 2;

    /// <summary>Binds JSON constructors.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (SqlJsonTransform.Recognizes(name))
        {
            return SqlJsonTransform.Bind(name, args);
        }

        if (name is not ("TO_JSON" or "JSON_QUOTE" or "ROW_TO_JSON" or "ARRAY_TO_JSON" or ObjectFunction or ArrayFunction))
        {
            return null;
        }

        if (InvalidCount(name, args.Count))
        {
            throw new FormatException("Invalid JSON constructor argument count.");
        }

        var declarations = Declarations(name, args);
        return SqlDeclaredReader<T>.Bind(
            row =>
            {
                var values = new object?[args.Count];
                for (var i = 0; i < args.Count; i++)
                {
                    values[i] = ConvertDeclared(args[i](row), declarations[i]);
                }

                return Create(name, values);
            },
            "JSON");
    }

    /// <summary>Creates a JSON result.</summary>
    /// <param name="name">Constructor.</param>
    /// <param name="values">Values.</param>
    /// <returns>JSON text or SQL null.</returns>
    /// <exception cref="FormatException">Invalid operand.</exception>
    internal static string? Create(string name, object?[] values)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        if (name == ObjectFunction)
        {
            writer.WriteStartObject();
            for (var i = 0; i < values.Length; i += PairSize)
            {
                if (values[i] is null)
                {
                    continue;
                }

                writer.WritePropertyName(Convert.ToString(values[i], CultureInfo.InvariantCulture)!);
                Write(writer, values[i + 1]);
            }

            writer.WriteEndObject();
        }
        else if (name == ArrayFunction)
        {
            Write(writer, values);
        }
        else
        {
            var value = values[0];
            if (value is null)
            {
                return null;
            }

            if ((name == "ROW_TO_JSON" && value is not IReadOnlyDictionary<string, object?>)
                || (name == "ARRAY_TO_JSON" && value is not IList))
            {
                throw new FormatException("Invalid JSON constructor operand.");
            }

            Write(writer, value);
        }

        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Resolves document declarations once, skipping object keys.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Constructor.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Types used for embedding JSON values.</returns>
    private static string?[] Declarations<T>(string name, List<Func<T, object?>> args)
    {
        var declarations = new string?[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            if (name != ObjectFunction || i % PairSize != 0)
            {
                declarations[i] = SqlCastReader<T>.TypeOf(args[i].Target);
            }
        }

        return declarations;
    }

    /// <summary>Converts explicitly declared JSON leaves before embedding.</summary>
    /// <param name="value">SQL value.</param>
    /// <param name="type">Declared type.</param>
    /// <returns>JSON leaves or the original value.</returns>
    private static object? ConvertDeclared(object? value, string? type)
    {
        if (value is null || type is null)
        {
            return value;
        }

        if (string.Equals(type, "JSON", StringComparison.OrdinalIgnoreCase))
        {
            return JsonElement.Parse(SqlMath.Text(value)!);
        }

        if (type.StartsWith("JSON", StringComparison.OrdinalIgnoreCase) && type.EndsWith("[]", StringComparison.Ordinal) && value is IEnumerable items)
        {
            var converted = new List<object?>();
            foreach (var item in items)
            {
                converted.Add(ConvertDeclared(item, type[..^"[]".Length]));
            }

            return converted;
        }

        return value;
    }

    /// <summary>Validates constructor arity.</summary>
    /// <param name="name">Constructor.</param>
    /// <param name="count">Argument count.</param>
    /// <returns>Whether invalid.</returns>
    private static bool InvalidCount(string name, int count) => name == ObjectFunction ? count % PairSize != 0 : name != ArrayFunction && count != 1;

    /// <summary>Unwraps carriers that write as their text or stored payload.</summary>
    /// <param name="value">SQL value.</param>
    /// <returns>Value to write.</returns>
    private static object? Plain(object? value) => value switch
    {
        Variant variant => variant.Value,
        SqlUnion.Value union => new Dictionary<string, object?> { [union.Label] = union.Member },
        _ => value,
    };

    /// <summary>Writes a supported SQL value.</summary>
    /// <param name="writer">JSON writer.</param>
    /// <param name="value">SQL value.</param>
    /// <exception cref="FormatException">Unsupported value.</exception>
    private static void Write(Utf8JsonWriter writer, object? value)
    {
        value = Plain(value);
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
                break;
            }

            case JsonElement document:
            {
                document.WriteTo(writer);
                break;
            }

            case string text:
            {
                writer.WriteStringValue(text);
                break;
            }

            case bool boolean:
            {
                writer.WriteBooleanValue(boolean);
                break;
            }

            case IReadOnlyDictionary<string, object?> fields:
            {
                writer.WriteStartObject();
                foreach (var field in fields)
                {
                    writer.WritePropertyName(field.Key);
                    Write(writer, field.Value);
                }

                writer.WriteEndObject();
                break;
            }

            case SqlMap map:
            {
                WriteMap(writer, map);
                break;
            }

            case IEnumerable items:
            {
                WriteArray(writer, items);
                break;
            }

            default:
            {
                WriteScalar(writer, value);
                break;
            }
        }
    }

    /// <summary>Writes a finite number as a JSON number and any other scalar as the text of a cast to VARCHAR.</summary>
    /// <param name="writer">JSON output.</param>
    /// <param name="value">SQL scalar.</param>
    /// <exception cref="FormatException">An application object has no SQL type.</exception>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        var text = SqlMath.Text(value)!;
        if (SqlComparison.IsNumber(value) && (value is not (float or double) || double.IsFinite(SqlWideMath.ToDouble(value))))
        {
            writer.WriteRawValue(text);
        }
        else
        {
            // Only SQL types have a text form.
            _ = SqlTypeInspection.Infer(value);
            writer.WriteStringValue(text);
        }
    }

    /// <summary>Writes ordered map properties.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="map">Ordered map.</param>
    /// <exception cref="FormatException">Invalid or colliding keys.</exception>
    private static void WriteMap(Utf8JsonWriter writer, SqlMap map)
    {
        writer.WriteStartObject();
        var names = map.Count > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
        for (var index = 0; index < map.Count; index++)
        {
            var entry = map[index];
            var key = entry.Key;
            var name = key switch
            {
                IConvertible scalar when Type.GetTypeCode(key.GetType()) is >= TypeCode.SByte and <= TypeCode.Decimal => scalar.ToString(CultureInfo.InvariantCulture),
                _ => SqlMath.Text(key)!,
            };

            if (names is not null && !names.Add(name))
            {
                throw new FormatException("Map keys produce duplicate JSON property names.");
            }

            writer.WritePropertyName(name);
            Write(writer, entry.Value);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes array elements recursively.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="items">Elements.</param>
    private static void WriteArray(Utf8JsonWriter writer, IEnumerable items)
    {
        writer.WriteStartArray();
        foreach (var item in items)
        {
            Write(writer, item);
        }

        writer.WriteEndArray();
    }
}
