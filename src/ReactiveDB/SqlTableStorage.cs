// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Persists SQL schemas with replacement records and stores only touched keys in later journal entries.</summary>
internal static class SqlTableStorage
{
    /// <summary>Versioned decimal cell tag; the numeric version distinguishes it from stored struct fields.</summary>
    private const string DecimalTag = "$decimal";

    /// <summary>Version of the exact decimal coefficient encoding.</summary>
    private const int DecimalVersion = 1;

    /// <summary>Persisted property name of the decimal scale.</summary>
    private const string DecimalScaleProperty = "scale";

    /// <summary>Version following the name and declaration.</summary>
    private const int Version = 2;

    /// <summary>Complete rows or incremental upserts.</summary>
    private const int Rows = Version + 1;

    /// <summary>Original rows removed by the transaction.</summary>
    private const int Deletes = Rows + 1;

    /// <summary>Writes the declaration on creation and compaction, or a null marker for a delta.</summary>
    /// <param name="writer">Enclosing table record.</param>
    /// <param name="table">Committed candidate.</param>
    /// <param name="staged">Pending changes, absent during compaction.</param>
    /// <param name="previous">Baseline for deleted keys.</param>
    /// <param name="token">Serialization cancellation.</param>
    internal static void Write(Utf8JsonWriter writer, SqlTable table, SqlTable? staged, ITableState? previous, CancellationToken token)
    {
        var changes = staged?.Changes;
        var state = table.Data.Current;
        var hidden = table.Layout.KeyColumns.IsEmpty;
        if (changes is null)
        {
            writer.WriteStringValue(table.Layout.Declaration);
            writer.WriteNumberValue(state.Version);
            WriteRows(writer, state.Rows.Values, table.Layout, hidden, token);
            if (HasStoredIndexes(table))
            {
                WriteIndexes(writer, table);
            }

            return;
        }

        writer.WriteNullValue();
        writer.WriteNumberValue(state.Version);
        WriteChanges(writer, table, changes.Keys, (SqlTable)previous!, token);
        if (staged!.IndexesChanged)
        {
            WriteIndexes(writer, table);
        }
    }

    /// <summary>Recreates a SQL table using only its stored schema.</summary>
    /// <param name="entry">Full table record.</param>
    /// <param name="foreign">Whether the payload was written with another IANA release.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Recovered table.</returns>
    internal static SqlTable Read(JsonElement entry, bool foreign, CancellationToken token)
    {
        var layout = new SqlLayout(RecoveryContent.Text(entry[1]));
        if (foreign && layout.HasGenerated)
        {
            var deferred = new SqlDeferredRows(layout);
            deferred.Load(entry[Rows], token);
            var shell = Defer(entry, layout, deferred);
            if (entry.GetArrayLength() > Deletes)
            {
                ReadIndexes(entry[Deletes], shell, token);
            }

            return shell;
        }

        var rows = ImmutableDictionary.CreateBuilder<object, SqlRecord>();
        foreach (var item in entry[Rows].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(item, layout);
            rows.Add(row.Key, row);
        }

        var result = Restore(entry, layout, rows);
        if (layout.EmptyIndexes.Length != 0)
        {
            result.RecoverIndexes(null, ((IDictionary<object, SqlRecord>)result.Data.Current.Rows).Keys, token);
        }

        if (entry.GetArrayLength() > Deletes)
        {
            ReadIndexes(entry[Deletes], result, token);
        }

        return result;
    }

    /// <summary>Replays deletions and upserts against a recovered table.</summary>
    /// <param name="entry">Journal delta.</param>
    /// <param name="previous">Prior committed state.</param>
    /// <param name="foreign">Whether the payload was written with another IANA release.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Updated snapshot.</returns>
    internal static SqlTable Apply(JsonElement entry, SqlTable previous, bool foreign, CancellationToken token) =>
        previous.Deferred is not null || (foreign && previous.Layout.HasGenerated)
            ? ApplyDeferred(entry, previous, token)
            : ApplyRows(entry, previous, token);

    /// <summary>Attaches complete rows and builds the indexes that a deferred table declares.</summary>
    /// <param name="name">Stored relation name.</param>
    /// <param name="table">Deferred table with empty indexes.</param>
    /// <param name="rows">Rows with the generated values of the embedded release.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Complete table.</returns>
    internal static SqlTable Settle(string name, SqlTable table, ImmutableDictionary<object, SqlRecord> rows, CancellationToken token)
    {
        var result = new SqlTable(table.Layout, Attach(name, table.Data.Current.Version, rows), table.ObjectId) { PersistObjectId = table.PersistObjectId };
        result.RecoverIndexes(table, ((IDictionary<object, SqlRecord>)rows).Keys, token);
        return result;
    }

    /// <summary>Reads the converted ordinary cells of one persisted row.</summary>
    /// <param name="item">One persisted row.</param>
    /// <param name="layout">Bound declaration.</param>
    /// <param name="identity">Hidden identity of a keyless row, or null.</param>
    /// <returns>Cells in declaration order with empty generated cells.</returns>
    internal static object?[] ReadCells(JsonElement item, SqlLayout layout, out long? identity)
    {
        var values = ReadValues(item, layout, out identity);
        layout.Convert(values);
        return values;
    }

    /// <summary>Encodes the ordinary cells of a row in their stored form, which is equal for equal cells.</summary>
    /// <param name="values">Converted cells.</param>
    /// <param name="layout">Bound declaration.</param>
    /// <returns>Stored text.</returns>
    internal static string Cells(object?[] values, SqlLayout layout)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteRow(writer, new(layout, values), layout, false);
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Replays a delta and keeps the indexes current.</summary>
    /// <param name="entry">Journal delta.</param>
    /// <param name="previous">Prior committed state.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Updated snapshot.</returns>
    private static SqlTable ApplyRows(JsonElement entry, SqlTable previous, CancellationToken token)
    {
        var rows = previous.Data.Current.Rows.ToBuilder();
        var rebuild = entry.GetArrayLength() > Deletes + 1;
        var keys = rebuild || !HasIndexes(previous) ? null : new HashSet<object>();
        foreach (var item in entry[Deletes].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var key = ReadRow(item, previous.Layout).Key;
            _ = keys?.Add(key);
            _ = rows.Remove(key);
        }

        foreach (var item in entry[Rows].EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var row = ReadRow(item, previous.Layout);
            _ = keys?.Add(row.Key);
            rows[row.Key] = row;
        }

        var result = Restore(entry, previous.Layout, rows);
        result.ObjectId = previous.ObjectId;
        result.PersistObjectId = previous.PersistObjectId;
        if (rebuild)
        {
            result.RecoverIndexes(null, ((IDictionary<object, SqlRecord>)result.Data.Current.Rows).Keys, token);
            ReadIndexes(entry[Deletes + 1], result, token);
        }
        else if (keys is not null)
        {
            result.RecoverIndexes(previous, keys, token);
        }

        return result;
    }

    /// <summary>Replays a delta without computing generated values or indexes.</summary>
    /// <param name="entry">Journal delta.</param>
    /// <param name="previous">Prior committed state.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Deferred table with empty indexes.</returns>
    private static SqlTable ApplyDeferred(JsonElement entry, SqlTable previous, CancellationToken token)
    {
        var deferred = previous.Deferred ?? SqlDeferredRows.From(previous, token);
        deferred.Apply(SqlSchemaNames.Display(RecoveryContent.Text(entry[0])), entry[Deletes], entry[Rows], token);
        var result = Defer(entry, previous.Layout, deferred);
        result.ObjectId = previous.ObjectId;
        result.PersistObjectId = previous.PersistObjectId;
        if (entry.GetArrayLength() > Deletes + 1)
        {
            ReadIndexes(entry[Deletes + 1], result, token);
        }
        else
        {
            result.RecoverIndexes(previous, ((IDictionary<object, SqlRecord>)previous.Data.Current.Rows).Keys, token);
        }

        return result;
    }

    /// <summary>Creates a table that has no rows until recovery settles it.</summary>
    /// <param name="entry">Table record.</param>
    /// <param name="layout">SQL schema.</param>
    /// <param name="rows">Rows without generated values.</param>
    /// <returns>Deferred table.</returns>
    private static SqlTable Defer(JsonElement entry, SqlLayout layout, SqlDeferredRows rows)
    {
        var name = RecoveryContent.Text(entry[0]);
        var data = Attach(name, entry[Version].GetInt64(), ImmutableDictionary<object, SqlRecord>.Empty);
        return new(layout, data, LegacyIdentity(name)) { PersistObjectId = false, Deferred = rows };
    }

    /// <summary>Writes the upserts and deletes of one delta.</summary>
    /// <param name="writer">Enclosing table record.</param>
    /// <param name="table">Committed candidate.</param>
    /// <param name="keys">Touched identities.</param>
    /// <param name="previous">Baseline for deleted keys.</param>
    /// <param name="token">Serialization cancellation.</param>
    private static void WriteChanges(Utf8JsonWriter writer, SqlTable table, ICollection<object> keys, SqlTable previous, CancellationToken token)
    {
        var hidden = table.Layout.KeyColumns.IsEmpty;
        var rows = table.Data.Current.Rows;
        var before = previous.Data.Current.Rows;

        // With another IANA release, a computed key cannot show which row an upsert replaced. The deletes then list both rows.
        var listed = table.Layout.Zoned && table.Layout.HasGeneratedKey;
        var removed = new List<SqlRecord>();
        writer.WriteStartArray();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (rows.TryGetValue(key, out var row))
            {
                WriteRow(writer, row, table.Layout, hidden);
                if (!listed)
                {
                    continue;
                }

                removed.Add(row);
            }

            if (before.TryGetValue(key, out var old))
            {
                removed.Add(old);
            }
        }

        writer.WriteEndArray();
        WriteRows(writer, removed, table.Layout, hidden, token);
    }

    /// <summary>Checks whether replay must track the touched row identities.</summary>
    /// <param name="table">Prior snapshot.</param>
    /// <returns>Whether any indexes require incremental maintenance.</returns>
    private static bool HasIndexes(SqlTable table) => table.Indexes.Length != 0 || table.Lookups.Length != 0 || table.Methods.Length != 0 || table.FullText is not null;

    /// <summary>Appends the current standalone definitions without serializing index nodes.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="table">Current table.</param>
    private static void WriteIndexes(Utf8JsonWriter writer, SqlTable table)
    {
        writer.WriteStartArray();
        for (var index = table.Layout.EmptyIndexes.Length; index < table.Indexes.Length; index++)
        {
            Write(table.Indexes[index], true);
        }

        foreach (var lookup in table.Lookups)
        {
            Write(lookup.Projection, false);
        }

        foreach (var method in table.Methods)
        {
            SqlMethodStorage.Write(writer, method.Definition);
        }

        if (table.FullText is not null)
        {
            SqlFtsStorage.Write(writer, table.FullText);
        }

        if (table.PersistObjectId)
        {
            writer.WriteStartObject();
            writer.WriteNumber("table_oid", table.ObjectId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        void Write(SqlUniqueIndex projection, bool unique)
        {
            writer.WriteStartArray();
            writer.WriteStringValue(projection.Name);
            writer.WriteBooleanValue(unique);
            var fields = string.Join(',', projection.Fields(table.Layout.Columns));
            if (projection.Guard is { } guard)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(fields);
                writer.WriteStringValue(guard.Column);
                if (guard.Integer is { } literal)
                {
                    writer.WriteNumberValue(literal);
                }
                else
                {
                    writer.WriteBooleanValue(guard.IsNull);
                }

                writer.WriteEndArray();
            }
            else
            {
                writer.WriteStringValue(fields);
            }

            writer.WriteEndArray();
        }
    }

    /// <summary>Rebuilds named indexes from the final rows of a schema change.</summary>
    /// <param name="definitions">Stored declarations.</param>
    /// <param name="table">Recovered version.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <exception cref="InvalidDataException">More than one full-text definition is present.</exception>
    private static void ReadIndexes(JsonElement definitions, SqlTable table, CancellationToken token)
    {
        const int fields = 2;
        var hasFullText = false;
        foreach (var item in definitions.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
            {
                ReadObjectIndex(item, table, token, ref hasFullText);
                continue;
            }

            var names = item[fields];
            SqlIndexGuard? guard = null;
            if (names.ValueKind == JsonValueKind.Array)
            {
                const int guardFields = 3;
                if (names.GetArrayLength() != guardFields)
                {
                    throw new InvalidDataException("Invalid partial index definition.");
                }

                var column = RecoveryContent.Text(names[1]);
                var test = names[fields];
                guard = test.ValueKind == JsonValueKind.Number ? new(column, false, test.GetInt64()) : new(column, test.GetBoolean());
                names = names[0];
            }

            table.AddIndex(RecoveryContent.Text(item[0]), RecoveryContent.Text(names).Split(','), item[1].GetBoolean(), token, guard);
        }
    }

    /// <summary>Checks whether complete records need catalog metadata.</summary>
    /// <param name="table">Table to encode.</param>
    /// <returns>Whether identities or index declarations need storage.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasStoredIndexes(SqlTable table) =>
        table.PersistObjectId || table.Indexes.Length != table.Layout.EmptyIndexes.Length || table.Lookups.Length != 0 || table.Methods.Length != 0 || table.FullText is not null;

    /// <summary>Reads an object-shaped identity, access method or full-text index entry.</summary>
    /// <param name="item">Stored index entry.</param>
    /// <param name="table">Recovered table.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <param name="hasFullText">Whether a full-text declaration was already read.</param>
    /// <exception cref="InvalidDataException">An identity is invalid or a full-text declaration is duplicated.</exception>
    private static void ReadObjectIndex(JsonElement item, SqlTable table, CancellationToken token, ref bool hasFullText)
    {
        if (item.TryGetProperty("table_oid", out var identity))
        {
            table.PersistObjectId = true;
            table.ObjectId = identity.GetInt64();
            if (table.ObjectId <= 0)
            {
                throw new InvalidDataException("Invalid table object identity.");
            }

            return;
        }

        if (item.TryGetProperty(SqlMethodStorage.Tag, out _))
        {
            SqlMethodStorage.Restore(table, item, token);
            return;
        }

        if (hasFullText)
        {
            throw new InvalidDataException("Duplicate stored full-text definition.");
        }

        hasFullText = true;
        table.SetFullText(SqlFtsStorage.Read(item, table.Layout), token);
    }

    /// <summary>Writes a batch in declaration order.</summary>
    /// <param name="writer">Record destination.</param>
    /// <param name="rows">Records to encode.</param>
    /// <param name="layout">Bound declaration identifying generated cells.</param>
    /// <param name="hidden">Include the identity for a keyless row.</param>
    /// <param name="token">Serialization cancellation.</param>
    private static void WriteRows(Utf8JsonWriter writer, IEnumerable<SqlRecord> rows, SqlLayout layout, bool hidden, CancellationToken token)
    {
        writer.WriteStartArray();
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            WriteRow(writer, row, layout, hidden);
        }

        writer.WriteEndArray();
    }

    /// <summary>Preserves the original scalar encoding inside nested JSON arrays.</summary>
    /// <param name="writer">Journal or checkpoint writer.</param>
    /// <param name="value">Converted cell or element.</param>
    private static void WriteCell(Utf8JsonWriter writer, object? value)
    {
        if (value is ManagedGeometry geometry)
        {
            SqlExtensionStorage.Write(writer, SqlExtensionStorage.Geometry, geometry);
            return;
        }

        if (value is Variant variant)
        {
            SqlVariantStorage.Write(writer, variant);
            return;
        }

        if (value is BitString bits)
        {
            SqlBitStorage.Write(writer, bits);
            return;
        }

        if (value is SqlTuple tuple)
        {
            writer.WriteStartArray();
            for (var index = 0; index < tuple.Count; index++)
            {
                WriteCell(writer, tuple[index]);
            }

            writer.WriteEndArray();
            return;
        }

        if (value is SqlUnion.Value union)
        {
            writer.WriteStartObject();
            writer.WritePropertyName(union.Label);
            WriteCell(writer, union.Member);
            writer.WriteEndObject();
            return;
        }

        WriteNonBitCell(writer, value);
    }

    /// <summary>Encodes decimal, nested and textual cell values.</summary>
    /// <param name="writer">Checkpoint or journal writer.</param>
    /// <param name="value">Remaining cell value.</param>
    private static void WriteNonBitCell(Utf8JsonWriter writer, object? value)
    {
        if (value is ExactDecimal exact)
        {
            writer.WriteStartObject();
            writer.WriteNumber(DecimalTag, DecimalVersion);
            writer.WriteString("coefficient", exact.Coefficient.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.WriteNumber(DecimalScaleProperty, exact.Scale);
            writer.WriteEndObject();
            return;
        }

        if (value is SqlMap map)
        {
            writer.WriteStartObject();
            writer.WritePropertyName("$map");
            writer.WriteStartArray();
            foreach (var entry in map)
            {
                writer.WriteStartArray();
                WriteCell(writer, entry.Key);
                WriteCell(writer, entry.Value);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            return;
        }

        if (value is SqlStructValue fields)
        {
            writer.WriteStartObject();
            foreach (var field in fields)
            {
                writer.WritePropertyName(field.Key);
                WriteCell(writer, field.Value);
            }

            writer.WriteEndObject();
            return;
        }

        if (value is not ReadOnlyCollection<object?> items)
        {
            if (SqlExtensionStorage.TryWrite(writer, value))
            {
                return;
            }

            writer.WriteStringValue(value is null ? null : SqlTemporal.Canonical(value));
            return;
        }

        writer.WriteStartArray();
        for (var i = 0; i < items.Count; i++)
        {
            WriteCell(writer, items[i]);
        }

        writer.WriteEndArray();
    }

    /// <summary>Reads scalar text or nested elements for validation by the stored schema.</summary>
    /// <param name="cell">Serialized value.</param>
    /// <returns>Scalar text, null or a list of unconverted values.</returns>
    /// <exception cref="FormatException">The stored scalar has an invalid encoding.</exception>
    private static object? ReadCell(JsonElement cell)
    {
        if (cell.ValueKind == JsonValueKind.Object)
        {
            return ReadObjectCell(cell);
        }

        if (cell.ValueKind != JsonValueKind.Array)
        {
            return cell.ValueKind is JsonValueKind.Null or JsonValueKind.String
                ? cell.GetString()
                : throw new FormatException("Invalid stored scalar.");
        }

        var items = new object?[cell.GetArrayLength()];
        var i = 0;
        foreach (var item in cell.EnumerateArray())
        {
            items[i] = ReadCell(item);
            i++;
        }

        return items;
    }

    /// <summary>Restores tagged scalars or the fields of a stored object.</summary>
    /// <param name="cell">Serialized object.</param>
    /// <returns>Decoded object.</returns>
    /// <exception cref="FormatException">A field occurs more than once.</exception>
    private static object ReadObjectCell(JsonElement cell)
    {
        if (cell.TryGetProperty(SqlExtensionStorage.Tag, out _))
        {
            return SqlExtensionStorage.Read(cell);
        }

        if (cell.TryGetProperty(SqlVariantStorage.Tag, out _))
        {
            return SqlVariantStorage.Read(cell);
        }

        if (cell.TryGetProperty(SqlBitStorage.Tag, out var bitVersion) && bitVersion.ValueKind == JsonValueKind.Number)
        {
            return SqlBitStorage.Read(cell, bitVersion);
        }

        if (cell.TryGetProperty(DecimalTag, out var version) && version.ValueKind == JsonValueKind.Number)
        {
            return ReadDecimalCell(cell, version);
        }

        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in cell.EnumerateObject())
        {
            if (!fields.TryAdd(field.Name, ReadCell(field.Value)))
            {
                throw new FormatException("Duplicate stored field.");
            }
        }

        return fields;
    }

    /// <summary>Reads the versioned coefficient and validates the SQL decimal domain.</summary>
    /// <param name="cell">Encoded decimal cell.</param>
    /// <param name="version">Numeric codec version.</param>
    /// <returns>Stored decimal for declaration validation.</returns>
    /// <exception cref="InvalidDataException">Unsupported version or coefficient encoding.</exception>
    private static SqlExactDecimal.Stored ReadDecimalCell(JsonElement cell, JsonElement version)
    {
        if (!version.TryGetInt32(out var codec) || codec != DecimalVersion
            || !TryReadDecimalScale(cell, out var scale)
            || !cell.TryGetProperty("coefficient", out var encoded) || encoded.ValueKind != JsonValueKind.String
            || !Int128.TryParse(encoded.GetString(), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var coefficient)
            || SqlExactDecimal.Box(coefficient, scale) is not ExactDecimal exact)
        {
            throw new InvalidDataException("Invalid or unsupported exact decimal cell encoding.");
        }

        return new(exact);
    }

    /// <summary>Reads the stored fractional scale without accepting out-of-domain dimensions.</summary>
    /// <param name="cell">Encoded exact decimal cell.</param>
    /// <param name="scale">Parsed decimal scale.</param>
    /// <returns>Whether the value contains a valid scale.</returns>
    private static bool TryReadDecimalScale(JsonElement cell, out int scale)
    {
        scale = -1;
        return cell.TryGetProperty(DecimalScaleProperty, out var scaleValue) && scaleValue.ValueKind == JsonValueKind.Number
            && scaleValue.TryGetInt32(out scale) && scale is >= 0 and <= SqlExactDecimal.MaximumPrecision;
    }

    /// <summary>Encodes the identity and all cells of a single row.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="row">Record to persist.</param>
    /// <param name="layout">Bound declaration identifying generated cells.</param>
    /// <param name="hidden">Include the identity for a keyless row.</param>
    private static void WriteRow(Utf8JsonWriter writer, SqlRecord row, SqlLayout layout, bool hidden)
    {
        writer.WriteStartArray();
        if (hidden)
        {
            writer.WriteNumberValue((long)row.Key);
        }

        for (var index = 0; index < layout.Columns.Length; index++)
        {
            if (layout.Columns[index].GeneratedExpression is null)
            {
                WriteCell(writer, row.Values[index]);
            }
        }

        writer.WriteEndArray();
    }

    /// <summary>Restores the hidden identity and revalidates the stored scalar values.</summary>
    /// <param name="item">One persisted row.</param>
    /// <param name="layout">Bound declaration.</param>
    /// <returns>Typed storage values.</returns>
    private static SqlRecord ReadRow(JsonElement item, SqlLayout layout)
    {
        var values = ReadValues(item, layout, out var identity);
        return layout.Build(values, identity, recovering: true);
    }

    /// <summary>Reads the hidden identity and the unconverted cells.</summary>
    /// <param name="item">One persisted row.</param>
    /// <param name="layout">Bound declaration.</param>
    /// <param name="identity">Hidden identity of a keyless row, or null.</param>
    /// <returns>Unconverted cells in declaration order.</returns>
    /// <exception cref="InvalidDataException">Malformed row width.</exception>
    private static object?[] ReadValues(JsonElement item, SqlLayout layout, out long? identity)
    {
        var hidden = layout.KeyColumns.IsEmpty;
        var values = new object?[layout.Columns.Length];
        if (item.GetArrayLength() != layout.StoredWidth + (hidden ? 1 : 0))
        {
            throw new InvalidDataException("Stored row width does not match its table declaration.");
        }

        var cells = item.EnumerateArray();
        identity = null;
        if (hidden)
        {
            _ = cells.MoveNext();
            identity = cells.Current.GetInt64();
        }

        for (var index = 0; index < values.Length; index++)
        {
            if (layout.Columns[index].GeneratedExpression is not null)
            {
                continue;
            }

            _ = cells.MoveNext();
            values[index] = ReadCell(cells.Current);
        }

        return values;
    }

    /// <summary>Assigns repeatable identities to tables written before catalog identities existed.</summary>
    /// <param name="name">Stored relation name.</param>
    /// <returns>Positive legacy object identifier.</returns>
    private static long LegacyIdentity(string name)
    {
        const ulong seed = 14_695_981_039_346_656_037UL;
        const ulong multiplier = 1_099_511_628_211UL;
        const ulong mask = 0x3FFFFFFFFFFFFFFFUL;
        var hash = seed;
        foreach (var character in name)
        {
            hash = unchecked((hash ^ character) * multiplier);
        }

        return (long)(hash & mask) + 1;
    }

    /// <summary>Attaches the recovered index to its original version.</summary>
    /// <param name="entry">Table record.</param>
    /// <param name="layout">SQL schema.</param>
    /// <param name="rows">Reconstructed index.</param>
    /// <returns>Isolated table.</returns>
    private static SqlTable Restore(JsonElement entry, SqlLayout layout, ImmutableDictionary<object, SqlRecord>.Builder rows)
    {
        var name = RecoveryContent.Text(entry[0]);
        return new(layout, Attach(name, entry[Version].GetInt64(), rows.ToImmutable()), LegacyIdentity(name)) { PersistObjectId = false };
    }

    /// <summary>Creates the primary index of one recovered version.</summary>
    /// <param name="name">Stored relation name.</param>
    /// <param name="version">Table version.</param>
    /// <param name="rows">Indexed rows.</param>
    /// <returns>Isolated index.</returns>
    private static Table<object, SqlRecord> Attach(string name, long version, ImmutableDictionary<object, SqlRecord> rows) =>
        new(new TableDefinition<object, SqlRecord>(name, static row => row.Key), new(version, rows));
}
