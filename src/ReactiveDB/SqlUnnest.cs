// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Streams lists side by side for each qualifying input row.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal sealed class SqlUnnest<T>
{
    /// <summary>Bound list readers, requested depths and optional subscript dimensions.</summary>
    private readonly List<(Func<T, object?> Read, int Depth, Func<T, object?>? Dimension)> _inputs = [];

    /// <summary>Projection over the source and current elements.</summary>
    private readonly SqlRowProjector<(T Source, object?[] Cells)> _projector;

    /// <summary>Conditional roots evaluated once for a nonempty input expansion.</summary>
    private List<Func<T, object?>>? _choices;

    /// <summary>Initializes a new instance of the <see cref="SqlUnnest{T}"/> class.</summary>
    /// <param name="names">Expressions replaced by their final labels.</param>
    /// <param name="columns">Source bindings.</param>
    internal SqlUnnest(string[] names, Dictionary<string, Func<T, object?>> columns)
    {
        var bindings = new Dictionary<string, Func<(T Source, object?[] Cells), object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, read) in columns)
        {
            bindings.Add(name, BindInput(read));
        }

        var expressions = new string[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(names[i]);
            var input = alias.Success ? alias.Groups["input"].Value : names[i];
            var rewritten = Rewrite(input, columns, bindings);
            names[i] = alias.Success ? SqlIdentifier.Decode(alias.Groups["output"].Value) : input;
            expressions[i] = rewritten;
        }

        Declarations = new string?[names.Length];
        var policies = new SqlTextPolicy[names.Length];
        var readers = SqlProjection.BindAliases(expressions, bindings);
        var output = new Dictionary<string, Func<(T Source, object?[] Cells), object?>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < names.Length; i++)
        {
            var reader = readers[expressions[i]];
            output[names[i]] = reader;
            Declarations[i] = SqlStaticType.Of(reader);
            policies[i] = SqlCollatedReader<(T Source, object?[] Cells)>.Of(reader);
        }

        Policies = Array.Exists(policies, static policy => policy.IsDefined) ? policies : null;
        _projector = new(names, output);
    }

    /// <summary>Gets the output types known without reading rows.</summary>
    internal string?[] Declarations { get; }

    /// <summary>Gets the collation of each output, or null when no output has one.</summary>
    internal SqlTextPolicy[]? Policies { get; }

    /// <summary>Expands rows lazily with per-enumerator cursor storage.</summary>
    /// <param name="source">Input stream.</param>
    /// <param name="filter">Predicate applied before list evaluation.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Projected rows with exhausted inputs padded by null.</returns>
    internal async IAsyncEnumerable<Row> Read(IAsyncEnumerable<T> source, Func<T, bool?>? filter, [EnumeratorCancellation] CancellationToken token)
    {
        var cursors = new SqlListCursor[_inputs.Count];
        var cells = new object?[_inputs.Count + (_choices?.Count ?? 0)];
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (filter is not null && filter(row) != true)
            {
                continue;
            }

            for (var i = 0; i < cursors.Length; i++)
            {
                var input = _inputs[i];
                var value = input.Read(row);
                if (input.Dimension is { } dimension)
                {
                    var dimensionValue = dimension(row);
                    cursors[i].ResetPositions(SqlListDimensions.Positions(value, dimensionValue, token));
                }
                else
                {
                    cursors[i].Reset(value);
                }
            }

            for (long position = 1; Advance(cursors, cells, position, token); position++)
            {
                FillChoices(row, cells, position);
                yield return _projector.Project((row, cells));
            }
        }
    }

    /// <summary>Selects each conditional once, on the first emitted row of an expansion.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="cells">Enumerator-local values.</param>
    /// <param name="position">One-based output position.</param>
    private void FillChoices(T row, object?[] cells, long position)
    {
        if (_choices is null || position != 1)
        {
            return;
        }

        for (var i = 0; i < _choices.Count; i++)
        {
            cells[cells.Length - 1 - i] = _choices[i](row);
        }
    }

    /// <summary>Reserves one shared cell for sibling fields of the same conditional expression.</summary>
    /// <param name="read">Source projection.</param>
    /// <returns>Accessor over the current input and expansion cells.</returns>
    private Func<(T Source, object?[] Cells), object?> BindInput(Func<T, object?> read)
    {
        var choice = read.Target as SqlStructReader<T>.ChoiceField ?? (read.Target as SqlStructReader<T>)?.Conditional;
        if (choice is null)
        {
            return SqlCollatedReader<(T Source, object?[] Cells)>.Inherit(
                SqlStaticType.Attach<(T Source, object?[] Cells)>(row => read(row.Source), SqlStaticType.Of(read)),
                SqlCollatedReader<T>.Of(read));
        }

        _choices ??= [];
        var index = _choices.IndexOf(choice.Root);
        if (index < 0)
        {
            index = _choices.Count;
            _choices.Add(choice.Root);
        }

        var offset = index + 1;
        return row => choice.Extract(row.Cells[^offset]);
    }

    /// <summary>Advances all inputs even when earlier cursors yielded a value.</summary>
    /// <param name="cursors">Active list positions.</param>
    /// <param name="cells">Current projected elements.</param>
    /// <param name="position">One-based row position.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Whether at least one list produced a value.</returns>
    private bool Advance(SqlListCursor[] cursors, object?[] cells, long position, CancellationToken token)
    {
        var any = false;
        for (var i = 0; i < cursors.Length; i++)
        {
            var depth = _inputs[i].Depth;
            if (!cursors[i].Move(depth, token, out cells[i]))
            {
                continue;
            }

            any = true;
            if (depth == 0)
            {
                cells[i] = position;
            }
        }

        return any;
    }

    /// <summary>Substitutes bound element slots for expanding calls inside scalar expressions.</summary>
    /// <param name="text">Input expression.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="bindings">Expanded row accessors.</param>
    /// <returns>Scalar expression using element slots.</returns>
    private string Rewrite(string text, Dictionary<string, Func<T, object?>> columns, Dictionary<string, Func<(T Source, object?[] Cells), object?>> bindings)
    {
        var offset = 0;
        StringBuilder? result = null;
        foreach (var token in SqlUnnestSyntax.Calls.EnumerateMatches(text))
        {
            if (text[token.Index] is '\'' or '"')
            {
                continue;
            }

            var start = token.Index + token.Length;
            var end = SqlNesting.Close(text, start);
            var args = SqlGrammar.Split(text[start..end]);
            var depth = SqlUnnestSyntax.Depth(args, char.ToUpperInvariant(text[token.Index]) == 'G');
            var slot = _inputs.Count;
            var dimension = depth == 0 ? new SqlExpression<T>(args[1], columns).Bind() : null;
            var list = new SqlExpression<T>(args[0], columns).Bind();
            _inputs.Add((list, depth, dimension));
            var symbol = $"@{slot}$";
            var policy = depth == 0 ? default : SqlCollatedReader<T>.Of(list).Expand(depth);
            bindings.Add(symbol, SqlCollatedReader<(T Source, object?[] Cells)>.Inherit(
                SqlStaticType.Attach<(T Source, object?[] Cells)>(row => row.Cells[slot], depth == 0 ? "BIGINT" : SqlStaticType.Element(SqlStaticType.Of(list), depth)),
                policy));
            result ??= new();
            _ = result.Append(text, offset, token.Index - offset).Append(symbol);
            offset = end + 1;
        }

        return result is null ? text : result.Append(text.AsSpan(offset)).ToString();
    }
}
