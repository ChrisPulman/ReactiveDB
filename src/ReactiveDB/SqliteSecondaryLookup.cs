// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Maps a physical secondary index record to a signed rowid or a complete table key.</summary>
[DebuggerDisplay("{Info.Name}, record width = {_width}")]
internal sealed class SqliteSecondaryLookup
{
    /// <summary>Indexed fields, excluding appended locator components.</summary>
    private readonly List<SqliteIndexField> _fields;

    /// <summary>Secondary record positions in primary key order.</summary>
    private readonly int[] _positions;

    /// <summary>Exact physical record width including appended locator fields.</summary>
    private readonly int _width;

    /// <summary>Initializes a new instance of the <see cref="SqliteSecondaryLookup"/> class.</summary>
    /// <param name="info">Owning table declaration.</param>
    /// <param name="fields">Indexed fields in declaration order.</param>
    /// <param name="terms">Secondary key ordering.</param>
    /// <param name="primary">Storage key ordering, empty for a rowid table.</param>
    internal SqliteSecondaryLookup(
        SqliteTableInfo info,
        List<SqliteIndexField> fields,
        (string Collation, bool Descending)[] terms,
        (string Collation, bool Descending)[] primary)
    {
        Info = info;
        _fields = fields;
        Terms = terms;
        Primary = primary;
        _positions = new int[primary.Length];
        Key = new object?[primary.Length];
        _width = info.WithoutRowId ? BindPositions() : terms.Length + 1;
    }

    /// <summary>Gets the table schema for named projection.</summary>
    internal SqliteTableInfo Info { get; }

    /// <summary>Gets secondary field ordering.</summary>
    internal (string Collation, bool Descending)[] Terms { get; }

    /// <summary>Gets table storage ordering.</summary>
    internal (string Collation, bool Descending)[] Primary { get; }

    /// <summary>Gets reusable primary components owned by this enumeration.</summary>
    internal object?[] Key { get; }

    /// <summary>Reads a signed rowid or fills the primary search key.</summary>
    /// <param name="record">Selected secondary index record.</param>
    /// <returns>Signed rowid, or zero for primary storage.</returns>
    /// <exception cref="InvalidDataException">The locator is malformed.</exception>
    internal long Locate(IReadOnlyList<object?> record)
    {
        if (record.Count != _width)
        {
            throw new InvalidDataException("Unexpected SQLite secondary index record width.");
        }

        if (!Info.WithoutRowId)
        {
            return record[^1] is long id ? id : throw new InvalidDataException("Invalid SQLite index rowid.");
        }

        for (var i = 0; i < _positions.Length; i++)
        {
            Key[i] = record[_positions[i]] ?? throw new InvalidDataException("Null SQLite primary locator.");
        }

        return 0;
    }

    /// <summary>Detects an index entry pointing at an unrelated table row.</summary>
    /// <param name="record">Physical secondary record.</param>
    /// <param name="row">Physical source record.</param>
    /// <param name="values">Resolved named table record.</param>
    /// <param name="bounds">Index comparison semantics.</param>
    /// <exception cref="InvalidDataException">The stored index key differs from the resolved row.</exception>
    internal void Validate(IReadOnlyList<object?> record, SqliteLogicalRow row, Dictionary<string, object?> values, SqliteSeekBounds bounds)
    {
        for (var i = 0; i < _fields.Count; i++)
        {
            if (bounds.CompareField(record[i], _fields[i].Read(row, values), i) != 0)
            {
                throw new InvalidDataException("SQLite secondary key differs from its table row.");
            }
        }
    }

    /// <summary>Reuses a primary field only when the index has the same column and collation.</summary>
    /// <returns>Total record width after appending missing primary fields in key order.</returns>
    private int BindPositions()
    {
        Array.Fill(_positions, -1);
        for (var i = 0; i < _fields.Count; i++)
        {
            var key = _fields[i].PrimaryKeyOrdinal - 1;
            if (key >= 0 && Terms[i].Collation == Primary[key].Collation)
            {
                _positions[key] = i;
            }
        }

        var width = _fields.Count;
        for (var i = 0; i < _positions.Length; i++)
        {
            if (_positions[i] < 0)
            {
                _positions[i] = width++;
            }
        }

        return width;
    }
}
