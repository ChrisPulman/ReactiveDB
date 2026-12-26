// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Formats immutable variant payloads without losing numeric precision.</summary>
internal static class SqlVariantText
{
    /// <summary>Renders a scalar as raw text or a container as compact JSON.</summary>
    /// <param name="value">The frozen payload.</param>
    /// <returns>The invariant textual representation.</returns>
    internal static string Render(object? value)
    {
        if (value is not IReadOnlyDictionary<string, object?> && value is not IReadOnlyList<object?>)
        {
            return Scalar(value);
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            Write(writer, value);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Writes a payload recursively using JSON string escaping.</summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The frozen payload.</param>
    private static void Write(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
            {
                writer.WriteNullValue();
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

            case IReadOnlyList<object?> items:
            {
                writer.WriteStartArray();
                foreach (var item in items)
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            }

            case bool boolean:
            {
                writer.WriteBooleanValue(boolean);
                break;
            }

            default:
            {
                WriteScalar(writer, value);
                break;
            }
        }
    }

    /// <summary>Writes a scalar as a JSON number or string.</summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The non-null scalar.</param>
    private static void WriteScalar(Utf8JsonWriter writer, object value)
    {
        if (IsJsonNumber(value))
        {
            writer.WriteRawValue(Scalar(value));
        }
        else
        {
            writer.WriteStringValue(Scalar(value));
        }
    }

    /// <summary>Determines whether a scalar can be written as a JSON number.</summary>
    /// <param name="value">The scalar payload.</param>
    /// <returns>Whether the value is a finite float or double.</returns>
    private static bool IsJsonNumber(object value) => value switch
    {
        float single => float.IsFinite(single),
        double number => double.IsFinite(number),
        _ => SqlComparison.IsNumber(value),
    };

    /// <summary>Formats a scalar without depending on the current culture.</summary>
    /// <param name="value">The scalar payload.</param>
    /// <returns>The raw scalar text.</returns>
    private static string Scalar(object? value) => value switch
    {
        null => "null",
        bool boolean => boolean ? "true" : "false",
        float number => number.ToString("R", CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTime timestamp => timestamp.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset timestamp => SqlSessionZone.Active?.RoundTrip(timestamp) ?? timestamp.ToString("O", CultureInfo.InvariantCulture),
        TimeSpan interval => interval.ToString("c", CultureInfo.InvariantCulture),
        NanosecondTimestamp => SqlTemporal.Format(value)!,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture)!,
        _ => value.ToString()!,
    };
}
