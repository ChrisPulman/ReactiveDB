// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Turns groups of columns into rows in source order.</summary>
internal sealed class SqlUnpivot
{
    /// <summary>Schema-driven selection.</summary>
    private static readonly Regex Columns = new(
        @"\ACOLUMNS\s*\((?<selector>[\s\S]+)\)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Source accessors.</summary>
    private readonly Dictionary<string, Func<Row, object?>> _columns;

    /// <summary>Source fields consumed by the mappings.</summary>
    private readonly HashSet<string> _used;

    /// <summary>Bound output groups.</summary>
    private readonly List<Entry> _entries = [];

    /// <summary>Output column positions shared by all rows.</summary>
    private readonly Dictionary<string, int> _positions;

    /// <summary>Parsed mappings.</summary>
    private readonly SqlUnpivotSyntax _syntax;

    /// <summary>Bound source.</summary>
    private readonly SqlResult _source;

    /// <summary>Initializes a new instance of the <see cref="SqlUnpivot"/> class.</summary>
    /// <param name="syntax">Parsed statement.</param>
    /// <param name="source">Input with a known schema.</param>
    internal SqlUnpivot(SqlUnpivotSyntax syntax, SqlResult source)
    {
        _syntax = syntax;
        _source = source;
#if NET11_0_OR_GREATER
        _columns = [with(source.Names.Length, StringComparer.OrdinalIgnoreCase)];
        _used = [with(source.Names.Length, StringComparer.OrdinalIgnoreCase)];
        _positions = [with(source.Names.Length, StringComparer.OrdinalIgnoreCase)];
#else
        _columns = new(source.Names.Length, StringComparer.OrdinalIgnoreCase);
        _used = new(source.Names.Length, StringComparer.OrdinalIgnoreCase);
        _positions = new(source.Names.Length, StringComparer.OrdinalIgnoreCase);
#endif
    }

    /// <summary>Builds a lazy projection with a fixed schema even for empty inputs.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>Output relation.</returns>
    /// <exception cref="FormatException">Empty mapping or conflicting names.</exception>
    internal SqlResult Bind(CancellationToken token)
    {
        foreach (var column in _source.Names)
        {
            _positions.Add(column, _positions.Count);
            _columns.Add(column, row => row[column]);
        }

        foreach (var item in SqlGrammar.Split(_syntax.Items))
        {
            Add(item);
        }

        _positions.Clear();
        var retained = Array.FindAll(_source.Names, name => !_used.Contains(name));
        string[] names = [.. retained, _syntax.Name, .. _syntax.Values];
        foreach (var name in names)
        {
            if (!_positions.TryAdd(name, _positions.Count))
            {
                throw new FormatException($"Duplicate UNPIVOT output '{name}'.");
            }
        }

        return Project(retained, names, token);
    }

    /// <summary>Resolves output declarations and conversions.</summary>
    /// <param name="retained">Carried fields.</param>
    /// <param name="names">Output names.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Bound result.</returns>
    private SqlResult Project(string[] retained, string[] names, CancellationToken token)
    {
        var sourceTypes = SourceTypes();
        var types = new string?[names.Length];
        var output = 0;
        for (var i = 0; i < _source.Names.Length; i++)
        {
            if (_used.Contains(_source.Names[i]))
            {
                continue;
            }

            types[output] = sourceTypes[i];
            output++;
        }

        types[retained.Length] = "VARCHAR";
        for (var i = 0; i < _syntax.Values.Length; i++)
        {
            var common = (string?)"NULL";
            foreach (var entry in _entries)
            {
                common = SqlSetType.Common(common, entry.Ordinals[i] < 0 ? null : sourceTypes[entry.Ordinals[i]]);
            }

            types[retained.Length + 1 + i] = common;
            Promote(i, common);
        }

        return new(names, Expand(retained, token), new(null, Match.Empty, types));
    }

    /// <summary>Converts all groups to one value position's common domain.</summary>
    /// <param name="index">Value position.</param>
    /// <param name="common">Common declaration.</param>
    private void Promote(int index, string? common)
    {
        if (common is null || common == "NULL")
        {
            return;
        }

        var convert = SqlSetType.Converter(common);
        foreach (var entry in _entries)
        {
            var selector = entry.Selectors[index];
            entry.Selectors[index] = row => SqlSetPlan.ConvertCell(selector(row), convert);
        }
    }

    /// <summary>Reads declared source types without enumerating rows.</summary>
    /// <returns>Source declarations.</returns>
    private string?[] SourceTypes()
    {
        var sourceTypes = SqlTableSource.DeclaredTypes(_source.Names.Length, _source.Origin);
        if (_source.Origin?.CastTypes is { } casts)
        {
            for (var i = 0; i < sourceTypes.Length; i++)
            {
                sourceTypes[i] = casts[i] ?? sourceTypes[i];
            }
        }

        return sourceTypes;
    }

    /// <summary>Expands a dynamic column list or binds one explicit entry.</summary>
    /// <param name="item">Mapping text.</param>
    /// <exception cref="ArgumentException">Unknown column exclusion.</exception>
    private void Add(string item)
    {
        var match = Columns.Match(item);
        if (!match.Success)
        {
            var alias = SqlGrammar.ColumnAlias.Match(item);
            var input = alias.Success ? alias.Groups["input"].Value : item;
            var group = input.StartsWith('(') && SqlNesting.Close(input, 1) == input.Length - 1 ? SqlGrammar.Split(input[1..^1]) : [input];
            BindGroup(group, SqlIdentifier.Decode(alias.Groups["output"].Value));
            return;
        }

        var star = new SqlStar(_source.Names, _source.Names);
        foreach (var field in star.Select(match.Groups["selector"].Value.Trim()))
        {
            BindGroup([field.Value], field.Name);
        }
    }

    /// <summary>Binds a tuple of expressions to the output value slots.</summary>
    /// <param name="group">One input per output.</param>
    /// <param name="label">Optional explicit label.</param>
    /// <exception cref="FormatException">Mismatched width or invalid expression.</exception>
    private void BindGroup(string[] group, string label)
    {
        if (group.Length != _syntax.Values.Length)
        {
            throw new FormatException("Each UNPIVOT group must match the VALUE column count.");
        }

        var selectors = new Func<Row, object?>[group.Length];
        var ordinals = new int[group.Length];
        for (var i = 0; i < group.Length; i++)
        {
            var field = group[i];
            if (_columns.TryGetValue(field, out var direct))
            {
                selectors[i] = direct;
            }
            else
            {
                var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                selectors[i] = new SqlExpression<Row>(field, _columns) { Reference = name => references.Add(name) }.Bind();
                if (references.Count != 1)
                {
                    throw new FormatException("An UNPIVOT expression must reference exactly one column.");
                }

                foreach (var name in references)
                {
                    field = name;
                }
            }

            var ordinal = _positions[field];
            ordinals[i] = direct is null ? -1 : ordinal;
            group[i] = _source.Names[ordinal];
            _ = _used.Add(field);
        }

        _entries.Add(new(label.Length == 0 ? string.Join('_', group) : label, selectors, ordinals));
    }

    /// <summary>Streams each input once and preserves group order.</summary>
    /// <param name="retained">Columns carried through unchanged.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Expanded output.</returns>
    private async IAsyncEnumerable<Row> Expand(string[] retained, [EnumeratorCancellation] CancellationToken token)
    {
        await using var cursor = _source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            object?[]? buffer = null;
            foreach (var entry in _entries)
            {
                token.ThrowIfCancellationRequested();
                buffer ??= new object?[_positions.Count];
                if (!Fill(entry, cursor.Current, buffer, retained.Length))
                {
                    continue;
                }

                for (var i = 0; i < retained.Length; i++)
                {
                    buffer[i] = cursor.Current[retained[i]];
                }

                yield return new SqlOutputRow(_positions, buffer);
                buffer = null;
            }
        }
    }

    /// <summary>Writes a tuple, skipping incomplete groups unless explicitly included.</summary>
    /// <param name="entry">Bound tuple.</param>
    /// <param name="row">Source row.</param>
    /// <param name="buffer">Destination.</param>
    /// <param name="offset">Name column position.</param>
    /// <returns>Whether to emit the tuple.</returns>
    private bool Fill(Entry entry, Row row, object?[] buffer, int offset)
    {
        buffer[offset] = entry.Label;
        foreach (var selector in entry.Selectors)
        {
            var value = selector(row);
            if (value is null && !_syntax.IncludeNulls)
            {
                return false;
            }

            offset++;
            buffer[offset] = value;
        }

        return true;
    }

    /// <summary>One label and the value expressions for a row.</summary>
    /// <param name="Label">Output name.</param>
    /// <param name="Selectors">Bound inputs.</param>
    /// <param name="Ordinals">Source positions.</param>
    private readonly record struct Entry(string Label, Func<Row, object?>[] Selectors, int[] Ordinals);
}
