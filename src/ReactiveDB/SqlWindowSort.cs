// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Sorts windows using visible outputs and hidden source values.</summary>
/// <typeparam name="T">Source row.</typeparam>
/// <param name="order">Ordering terms.</param>
/// <param name="bindings">Source and completed output bindings.</param>
/// <param name="outer">Enclosing scope.</param>
internal sealed class SqlWindowSort<T>(SqlOrder[] order, Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> bindings, SqlCorrelation? outer)
{
    /// <summary>Prebound hidden source accessors.</summary>
    private readonly Func<(T Source, Dictionary<string, object?> Result), object?>[] _readers = Bind(order, bindings, outer);

    /// <summary>Sorts results with stable source-position ties.</summary>
    /// <param name="source">Source rows.</param>
    /// <param name="results">Window outputs.</param>
    /// <param name="token">Query cancellation observed before each row's keys are read.</param>
    /// <returns>Ordered outputs.</returns>
    internal List<Dictionary<string, object?>> Apply(List<T> source, List<Dictionary<string, object?>> results, CancellationToken token)
    {
        var keys = new object?[order.Length][];
        for (var term = 0; term < order.Length; term++)
        {
            keys[term] = new object?[source.Count];
        }

        var indices = new int[source.Count];
        for (var i = 0; i < source.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            indices[i] = i;
            for (var j = 0; j < order.Length; j++)
            {
                keys[j][i] = order[j].Validate(_readers[j]((source[i], results[i])));
            }
        }

        AsyncWork.Sort(indices, (a, b) => Compare(keys, a, b), token);
        var output = new List<Dictionary<string, object?>>(results.Count);
        foreach (var index in indices)
        {
            output.Add(results[index]);
        }

        return output;
    }

    /// <summary>Binds hidden keys without replacing visible aliases.</summary>
    /// <param name="terms">Order, which receives the collation of each key.</param>
    /// <param name="scope">Source scope.</param>
    /// <param name="parent">Outer scope.</param>
    /// <returns>Input readers.</returns>
    private static Func<(T Source, Dictionary<string, object?> Result), object?>[] Bind(
        SqlOrder[] terms,
        Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> scope,
        SqlCorrelation? parent)
    {
        var readers = new Func<(T Source, Dictionary<string, object?> Result), object?>[terms.Length];
        for (var i = 0; i < terms.Length; i++)
        {
            var read = Read(terms[i].Name, scope, parent);
            terms[i] = terms[i].WithCollation(SqlCollatedReader<(T Source, Dictionary<string, object?> Result)>.Of(read));
            readers[i] = read;
        }

        return readers;
    }

    /// <summary>Resolves a hidden source key with the window ordering error contract.</summary>
    /// <param name="name">Key expression.</param>
    /// <param name="scope">Source bindings.</param>
    /// <param name="parent">Enclosing scope.</param>
    /// <returns>Reader.</returns>
    /// <exception cref="FormatException">Unknown ordering key.</exception>
    private static Func<(T Source, Dictionary<string, object?> Result), object?> Read(
        string name,
        Dictionary<string, Func<(T Source, Dictionary<string, object?> Result), object?>> scope,
        SqlCorrelation? parent)
    {
        try
        {
            return new SqlExpression<(T Source, Dictionary<string, object?> Result)>(name, scope) { Outer = parent }.Bind();
        }
        catch (ArgumentException exception)
        {
            throw new FormatException("Unknown window ordering key.", exception);
        }
    }

    /// <summary>Compares sort keys.</summary>
    /// <param name="keys">Values.</param>
    /// <param name="a">First position.</param>
    /// <param name="b">Second position.</param>
    /// <returns>Order.</returns>
    private int Compare(object?[][] keys, int a, int b)
    {
        for (var i = 0; i < order.Length; i++)
        {
            var value = order[i].Compare(keys[i][a], keys[i][b]);
            if (value != 0)
            {
                return value;
            }
        }

        return a.CompareTo(b);
    }
}
