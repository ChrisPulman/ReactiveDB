// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Reads the objects of a JSON file one by one. Fields are searched far beyond the first rows, because optional ones often appear late.</summary>
internal sealed class JsonRows
{
    /// <summary>Bytes of a file that are searched for fields before the rows are shown.</summary>
    private const long SearchedBytes = 64 * 1024 * 1024;

    /// <summary>Records between two reports of the position.</summary>
    private const int ReportedRecords = 256;

    /// <summary>Digits of a number that is read exactly.</summary>
    private const int ExactDigits = 28;

    /// <summary>Column of values that are not objects.</summary>
    private const string ValueName = "value";

    /// <summary>Full file path.</summary>
    private readonly string _path;

    /// <summary>Whether every line is a value of its own.</summary>
    private readonly bool _hasLines;

    /// <summary>Fields in the order of their first occurrence, with the form of the values that were seen.</summary>
    private readonly OrderedDictionary<string, ColumnFormat?> _fields = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="JsonRows"/> class.</summary>
    /// <param name="path">Full file path.</param>
    private JsonRows(string path)
    {
        _path = path;
        _hasLines = !FileCompression.DataExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Opens a file, finds its fields and reads its first rows.</summary>
    /// <param name="path">Full file path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    /// <exception cref="InputException">The text is not JSON.</exception>
    internal static async Task<RawRows> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var rows = new JsonRows(path);
        var sample = new List<RawRow>();
        var position = new ReadPosition();
        long count = 0;
        var isComplete = true;
        await foreach (var row in rows.ReadAsync(true, position, cancellationToken).ConfigureAwait(false))
        {
            count++;
            if (sample.Count < RawRows.SampleRows)
            {
                sample.Add(row);
            }

            if (position.Bytes <= SearchedBytes)
            {
                continue;
            }

            isComplete = false;
            break;
        }

        return new(FileCompression.Stem(path), rows.Columns(), sample.ConvertAll(rows.Widen), (progress, token) => rows.ReadAsync(false, progress, token))
        {
            Bytes = new FileInfo(path).Length,
            Count = isComplete ? count : null,
            HasTextDates = true,
        };
    }

    /// <summary>Converts a value. Objects and lists stay JSON text.</summary>
    /// <param name="element">Value.</param>
    /// <returns>CLR value, or null.</returns>
    private static object? Value(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => Number(element),
        _ => element.GetRawText(),
    };

    /// <summary>Reads a number without rounding it when that is possible.</summary>
    /// <param name="element">Number.</param>
    /// <returns>A whole, exact or approximate number.</returns>
    private static object Number(JsonElement element)
    {
        if (element.TryGetInt64(out var whole))
        {
            return whole;
        }

        var text = element.GetRawText();
        return text.Length <= ExactDigits && !text.AsSpan().ContainsAny('e', 'E') && element.TryGetDecimal(out var exact) ? exact : element.GetDouble();
    }

    /// <summary>Selects the form of a value. Programs write many decimals only for approximate numbers, and few for exact ones such as prices.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Form.</returns>
    private static ColumnFormat FormatOf(object value) =>
        value is decimal { Scale: > StoredFormats.UsualDecimals } exact && TypeGuess.IsReal(exact) ? StoredFormats.Real : StoredFormats.Of(value);

    /// <summary>Reads the lines of a file with one value on each. A damaged line does not hide the following ones.</summary>
    /// <param name="stream">Decompressed file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Values, or what is wrong with a line.</returns>
    private static async IAsyncEnumerable<(JsonElement Value, string? Problem)> LinesAsync(Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                yield return Parse(line);
            }
        }
    }

    /// <summary>Reads one line.</summary>
    /// <param name="line">JSON text.</param>
    /// <returns>Value, or what is wrong with it.</returns>
    private static (JsonElement Value, string? Problem) Parse(string line)
    {
        try
        {
            return (JsonElement.Parse(line), null);
        }
        catch (JsonException error)
        {
            return (default, $"The line is not JSON. {error.Message}");
        }
    }

    /// <summary>Describes the fields that were found.</summary>
    /// <returns>Columns.</returns>
    private TransferColumn[] Columns()
    {
        var names = UniqueNames.For([.. _fields.Keys]);
        var columns = new TransferColumn[names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(names[index], _fields.GetAt(index).Value ?? StoredFormats.Text);
        }

        return columns;
    }

    /// <summary>Gives a row the columns that were found after it.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Complete row.</returns>
    private RawRow Widen(RawRow row)
    {
        var values = new object?[_fields.Count];
        row.Values.CopyTo(values, 0);
        return row with { Values = values };
    }

    /// <summary>Reads every value of the file.</summary>
    /// <param name="learns">Whether new fields are remembered. Otherwise a row with one is damaged.</param>
    /// <param name="position">Receives the position in the file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows.</returns>
    private async IAsyncEnumerable<RawRow> ReadAsync(bool learns, ReadPosition position, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var stream = FileCompression.Open(_path);
        await using var closing = stream.ConfigureAwait(false);
        var file = FileCompression.Inner(stream);
        long number = 0;
        await foreach (var (element, problem) in (_hasLines ? LinesAsync(stream, cancellationToken) : ValuesAsync(stream, cancellationToken)).ConfigureAwait(false))
        {
            if (number % ReportedRecords == 0)
            {
                position.MoveTo(file.Position);
            }

            number++;
            yield return problem is null ? Row(number, element, learns) : new(number, [], problem);
        }

        position.Complete(file.Position);
    }

    /// <summary>Places the fields of an object.</summary>
    /// <param name="number">Row number.</param>
    /// <param name="element">Object, or another value.</param>
    /// <param name="learns">Whether new fields are remembered.</param>
    /// <returns>Row.</returns>
    private RawRow Row(long number, JsonElement element, bool learns)
    {
        var values = new object?[_fields.Count];
        string? problem = null;
        if (element.ValueKind is not JsonValueKind.Object)
        {
            problem = Place(ref values, ValueName, Value(element), learns);
            return new(number, values, problem);
        }

        foreach (var field in element.EnumerateObject())
        {
            problem ??= Place(ref values, field.Name, Value(field.Value), learns);
        }

        return new(number, values, problem);
    }

    /// <summary>Places one value.</summary>
    /// <param name="values">Values of the row, which grow with the number of fields.</param>
    /// <param name="name">Field.</param>
    /// <param name="value">Value.</param>
    /// <param name="learns">Whether a new field is remembered.</param>
    /// <returns>Null, or the reason why the row cannot be used.</returns>
    private string? Place(ref object?[] values, string name, object? value, bool learns)
    {
        var index = _fields.IndexOf(name);
        if (index < 0)
        {
            if (!learns)
            {
                return $"The field '{name}' has no column, because it first appears far behind the start of the file.";
            }

            index = _fields.Count;
            _fields.Add(name, null);
        }

        if (index >= values.Length)
        {
            Array.Resize(ref values, _fields.Count);
        }

        values[index] = value;
        if (learns && value is not null)
        {
            var known = _fields.GetAt(index).Value;
            _fields.SetAt(index, known is null ? FormatOf(value) : StoredFormats.Widen(known, FormatOf(value)));
        }

        return null;
    }

    /// <summary>Reads the items of a list, or values that follow each other.</summary>
    /// <param name="stream">Decompressed file.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Values.</returns>
    /// <exception cref="InputException">The text is damaged.</exception>
    private async IAsyncEnumerable<(JsonElement Value, string? Problem)> ValuesAsync(Stream stream, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var isList = await StartsListAsync(cancellationToken).ConfigureAwait(false);
        var values = JsonSerializer.DeserializeAsyncEnumerable(stream, JsonElements.Default.JsonElement, !isList, cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using var closing = values.ConfigureAwait(false);
        while (true)
        {
            try
            {
                if (!await values.MoveNextAsync().ConfigureAwait(false))
                {
                    yield break;
                }
            }
            catch (JsonException error)
            {
                throw new InputException($"{Path.GetFileName(_path)} is not valid JSON. {error.Message}");
            }

            yield return (values.Current, null);
        }
    }

    /// <summary>Reports whether the file holds one list.</summary>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Whether the first character opens a list.</returns>
    private async Task<bool> StartsListAsync(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(FileCompression.Open(_path));
        var buffer = new char[1];
        while (await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) != 0)
        {
            if (!char.IsWhiteSpace(buffer[0]))
            {
                return buffer[0] == '[';
            }
        }

        return false;
    }
}
