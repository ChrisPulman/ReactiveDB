// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB.StorageExchange;

/// <summary>Renders recovered values exactly: strings as UTF-8 hex and doubles as IEEE-754 bits.</summary>
internal static class ExchangeRendering
{
    /// <summary>SQL table query.</summary>
    private const string Query = "SELECT * FROM items ORDER BY id";

    /// <summary>Sequence position query.</summary>
    private const string SequenceQuery = "SELECT currval('ids') AS last";

    /// <summary>SQL projection of the typed table.</summary>
    private const string TypedQuery = "SELECT * FROM readings ORDER BY id";

    /// <summary>Renders every SQL table row and the sequence position as type-qualified invariant text.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Exact rendering.</returns>
    internal static async Task<string> RenderAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var text = new StringBuilder();
        await foreach (var row in snapshot.QuerySql(Query, token).ConfigureAwait(false))
        {
            var names = new string[row.Count];
            var index = 0;
            foreach (var pair in row)
            {
                names[index] = pair.Key;
                index++;
            }

            Array.Sort(names, StringComparer.Ordinal);
            foreach (var name in names)
            {
                _ = text.Append(name).Append('=');
                Append(text, row[name]);
                _ = text.Append(';');
            }

            _ = text.Append('\n');
        }

        await foreach (var row in snapshot.QuerySql(SequenceQuery, token).ConfigureAwait(false))
        {
            _ = text.Append("sequence=");
            Append(text, row["last"]);
            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Renders typed rows from the codec and their SQL projection, including column names as the observed schema.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Exact rendering.</returns>
    /// <exception cref="InvalidDataException">The generated row projection changed.</exception>
    internal static async Task<string> RenderTypedAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var columns = await snapshot.QuerySql("DESCRIBE SELECT * FROM readings", token).ToArrayAsync(token).ConfigureAwait(false);
        var properties = ExchangeJsonContext.Default.Reading.Properties;
        var schema = new StringBuilder();
        for (var index = 0; index < columns.Length; index++)
        {
            var property = properties[index];
            _ = schema.Append(columns[index]["column_name"]).Append(':').Append(property.Name).Append(':').Append(property.PropertyType).Append(';');
        }

        const string ExpectedSchema = "id:Id:System.Int32;sensor:Sensor:System.String;value:Value:System.Decimal;"
            + "ratio:Ratio:System.Nullable`1[System.Double];at:At:System.DateTimeOffset;tags:Tags:System.String[];";
        if (columns.Length != properties.Count || !schema.Equals(ExpectedSchema.AsSpan()))
        {
            throw new InvalidDataException($"Unexpected readings schema: {schema}");
        }

        var rows = await snapshot.Open(ReadingTable.Definition).ReadAsync(token).ToArrayAsync(token).ConfigureAwait(false);
        Array.Sort(rows, static (left, right) => left.Id.CompareTo(right.Id));
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            _ = text.Append("typed:Id=").Append(row.Id.ToString(CultureInfo.InvariantCulture)).Append(";Sensor=");
            Append(text, row.Sensor);
            _ = text.Append(";Value=");
            Append(text, row.Value);
            _ = text.Append(";Ratio=");
            Append(text, row.Ratio);
            _ = text.Append(";At=");
            Append(text, row.At);
            _ = text.Append(";Tags=");
            Append(text, row.Tags);
            _ = text.Append(";\n");
        }

        await foreach (var row in snapshot.QuerySql(TypedQuery, token).ConfigureAwait(false))
        {
            _ = text.Append("sql:");
            foreach (var pair in row)
            {
                _ = text.Append(pair.Key).Append('=');
                Append(text, pair.Value);
                _ = text.Append(';');
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    /// <summary>Appends one type-qualified value.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="value">Value to render.</param>
    internal static void Append(StringBuilder text, object? value)
    {
        if (value is null)
        {
            _ = text.Append("NULL");
        }
        else if (value is string item)
        {
            _ = text.Append("String:").Append(Convert.ToHexString(Encoding.UTF8.GetBytes(item)));
        }
        else if (value is byte[] bytes)
        {
            _ = text.Append("Byte[]:").Append(Convert.ToHexString(bytes));
        }
        else if (value is double number)
        {
            _ = text.Append("Double:").Append(BitConverter.DoubleToInt64Bits(number).ToString("X16", CultureInfo.InvariantCulture));
        }
        else if (value is DateTime moment)
        {
            _ = text.Append("DateTime:").Append(moment.ToString("O", CultureInfo.InvariantCulture)).Append(':').Append(moment.Kind);
        }
        else if (value is DateTimeOffset instant)
        {
            _ = text.Append("DateTimeOffset:").Append(instant.ToString("O", CultureInfo.InvariantCulture));
        }
        else if (value is IFormattable formattable)
        {
            _ = text.Append(value.GetType().Name).Append(':').Append(formattable.ToString(null, CultureInfo.InvariantCulture));
        }
        else if (value is IEnumerable items)
        {
            _ = text.Append(value.GetType().Name).Append(":[");
            foreach (var element in items)
            {
                Append(text, element);
                _ = text.Append(',');
            }

            _ = text.Append(']');
        }
        else
        {
            _ = text.Append(value.GetType().Name).Append(':').Append(value);
        }
    }
}
