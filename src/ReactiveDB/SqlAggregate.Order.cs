// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Orders groups by keys and aggregates that the projection renames or leaves out.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>The number of projected columns. Later outputs are sort keys that never reach the caller.</summary>
    private readonly int _visible;

    /// <summary>Gets a value indicating whether a sort key is missing from the projection.</summary>
    internal bool HasHiddenOrder => _outputs.Length != _visible;

    /// <summary>Removes the hidden sort keys from a completed group.</summary>
    /// <param name="row">The completed group.</param>
    /// <returns>The same row when every sort key is projected.</returns>
    internal Dictionary<string, object?> Reveal(Dictionary<string, object?> row)
    {
        if (!HasHiddenOrder)
        {
            return row;
        }

        var result = new Dictionary<string, object?>(_visible, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _visible; index++)
        {
            result.Add(_outputs[index].Name, row[_outputs[index].Name]);
        }

        return result;
    }

    /// <summary>Measures a sort key without its collation, direction and null placement.</summary>
    /// <param name="term">One sort term.</param>
    /// <returns>The length of the key.</returns>
    private static int KeyLength(string term)
    {
        var length = SqlGrammar.OrderTerm.Match(term).Groups["key"].Length;
        var tokens = SqlTokens.Tokenize(term[..length]);
        var depth = 0;
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            depth += SqlTokens.Depth(tokens[index].Kind);
            if (depth == 0 && index > 0 && SqlTokens.Upper(term, tokens[index]) == "COLLATE")
            {
                return tokens[index - 1].Start + tokens[index - 1].Length;
            }
        }

        return length;
    }

    /// <summary>Compares two expressions by text, or by the column that both name.</summary>
    /// <param name="left">The projected expression.</param>
    /// <param name="right">The sort key.</param>
    /// <param name="columns">The source columns.</param>
    /// <returns>Whether both read the same value.</returns>
    private static bool Same(string left, string right, Dictionary<string, Func<T, object?>> columns) =>
        left.Equals(right, StringComparison.OrdinalIgnoreCase)
        || (SqlQuotedNames.TryFind(columns, left, out var first) && SqlQuotedNames.TryFind(columns, right, out var second) && ReferenceEquals(first, second));

    /// <summary>Binds a sort key over the groups.</summary>
    /// <param name="key">The sort key.</param>
    /// <param name="bindings">The group readers.</param>
    /// <param name="reduce">Binds an aggregate call.</param>
    /// <returns>The group reader.</returns>
    /// <exception cref="FormatException">The key reads a column that is not grouped.</exception>
    private Func<object?[], object?> BindOrderKey(
        string key,
        Dictionary<string, Func<object?[], object?>> bindings,
        Func<string, string?, Func<object?[], object?>> reduce)
    {
        if (bindings.TryGetValue(key, out var known))
        {
            return known;
        }

        try
        {
            return new SqlExpression<object?[]>(key, bindings, true, reduce) { Outer = _binder.Outer }.Bind();
        }
        catch (Exception error) when (error is ArgumentException or FormatException)
        {
            throw new FormatException("ORDER BY must reference a projected column, a group key or an aggregate.", error);
        }
    }

    /// <summary>Lets HAVING use the projected names.</summary>
    /// <param name="bindings">The group readers, extended in place.</param>
    /// <returns>The same readers.</returns>
    private Dictionary<string, Func<object?[], object?>> NameOutputs(Dictionary<string, Func<object?[], object?>> bindings)
    {
        foreach (var output in _outputs.AsSpan(0, _visible))
        {
            bindings[output.Name] = output.Read;
        }

        return bindings;
    }

    /// <summary>Rewrites each sort key that is not an output to the output or hidden output with the same value.</summary>
    /// <param name="order">The ordering clause body.</param>
    /// <param name="expressions">The projected expressions, by output.</param>
    /// <param name="outputs">The projected outputs, extended by hidden sort keys.</param>
    /// <param name="scope">The group keys, source columns and group readers.</param>
    /// <param name="reduce">Binds an aggregate call.</param>
    /// <returns>An ordering clause that names outputs only.</returns>
    private string BindOrder(
        string order,
        string[] expressions,
        List<(string Name, Func<object?[], object?> Read)> outputs,
        (List<string> Keys, Dictionary<string, Func<T, object?>> Columns, Dictionary<string, Func<object?[], object?>> Bindings) scope,
        Func<string, string?, Func<object?[], object?>> reduce)
    {
        if (order.Length == 0)
        {
            return order;
        }

        var terms = SqlGrammar.Split(order);
        Dictionary<string, Func<object?[], object?>>? bindings = null;
        for (var index = 0; index < terms.Length; index++)
        {
            var length = KeyLength(terms[index]);
            var key = terms[index][..length];
            if (key.Length == 0 || char.IsAsciiDigit(key[0]) || key.Equals("ALL", StringComparison.OrdinalIgnoreCase)
                || outputs.Exists(output => output.Name.Equals(SqlIdentifier.Decode(key), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var position = Array.FindIndex(expressions, expression => Same(expression, key, scope.Columns));
            if (position < 0)
            {
                bindings ??= OrderBindings(scope.Columns, scope.Bindings);
                position = outputs.Count;
                outputs.Add(($"$order{position}$", BindOrderKey(key, bindings, reduce)));
            }

            terms[index] = string.Concat(SqlIdentifier.Quote(outputs[position].Name), terms[index].AsSpan(length));
        }

        return string.Join(", ", terms);
    }

    /// <summary>Lets sort keys use the qualified and unqualified names of each grouped column.</summary>
    /// <param name="columns">The source columns.</param>
    /// <param name="bindings">The group readers.</param>
    /// <returns>The extended group readers.</returns>
    private Dictionary<string, Func<object?[], object?>> OrderBindings(
        Dictionary<string, Func<T, object?>> columns,
        Dictionary<string, Func<object?[], object?>> bindings)
    {
        var result = new Dictionary<string, Func<object?[], object?>>(bindings, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, read) in columns)
        {
            var position = _keys.FindIndex(key => ReferenceEquals(key, read));
            if (position >= 0)
            {
                _ = result.TryAdd(name, GroupReader(position, read));
            }
        }

        return result;
    }
}
