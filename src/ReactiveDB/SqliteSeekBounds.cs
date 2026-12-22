// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;

namespace ReactiveDB;

/// <summary>Compares physical SQLite keys with detached inclusive prefix bounds.</summary>
[DebuggerDisplay("Lower = {Lower.Length}, Upper = {Upper.Length}")]
internal sealed class SqliteSeekBounds
{
    /// <summary>Text sorts immediately after numeric storage.</summary>
    private const int TextRank = 2;

    /// <summary>Blobs sort last.</summary>
    private const int BlobRank = 3;

    /// <summary>Index ordering in declaration order.</summary>
    private readonly (string Collation, bool Descending)[] _terms;

    /// <summary>Database text encoding.</summary>
    private readonly Encoding _encoding;

    /// <summary>Initializes a new instance of the <see cref="SqliteSeekBounds"/> class.</summary>
    /// <param name="terms">Declared columns.</param>
    /// <param name="encoding">Database encoding.</param>
    /// <param name="lower">First prefix.</param>
    /// <param name="upper">Last prefix.</param>
    /// <exception cref="ArgumentException">Bounds exceed the index width or are reversed.</exception>
    internal SqliteSeekBounds((string Collation, bool Descending)[] terms, Encoding encoding, object?[] lower, object?[] upper)
    {
        _terms = terms;
        _encoding = encoding;
        Lower = lower;
        Upper = upper;
        if (Math.Max(lower.Length, upper.Length) > terms.Length || Compare(lower, upper) > 0)
        {
            throw new ArgumentException("The SQLite index bounds are too wide or reversed.");
        }
    }

    /// <summary>Gets the inclusive lower prefix.</summary>
    internal object?[] Lower { get; }

    /// <summary>Gets the inclusive upper prefix.</summary>
    internal object?[] Upper { get; }

    /// <summary>Detaches caller-owned keys before deferred enumeration.</summary>
    /// <param name="key">Bound components.</param>
    /// <returns>A stable prefix in SQLite storage classes.</returns>
    /// <exception cref="ArgumentException">A component has no supported storage representation.</exception>
    internal static object?[] Copy(IReadOnlyList<object?> key)
    {
        ArgumentNullException.ThrowIfNull(key);
        var copy = new object?[key.Count];
        for (var i = 0; i < copy.Length; i++)
        {
            var value = key[i];
            copy[i] = value switch
            {
                null or long or string => value,
                int integer => (long)integer,
                double real when !double.IsNaN(real) => real,
                byte[] blob => blob.Clone(),
                _ => throw new ArgumentException("Expected null, integer, real, string or blob.", nameof(key)),
            };
        }

        return copy;
    }

    /// <summary>Checks a physical record against one endpoint.</summary>
    /// <param name="row">Decoded record.</param>
    /// <param name="bound">Prefix to compare.</param>
    /// <returns>Relative order of the row.</returns>
    /// <exception cref="InvalidDataException">The record is shorter than its declared index.</exception>
    internal int Order(IReadOnlyList<object?> row, object?[] bound) =>
        row.Count < _terms.Length ? throw new InvalidDataException("SQLite index record is truncated.") : Compare(row, bound);

    /// <summary>Ranks SQLite storage classes.</summary>
    /// <param name="value">A validated component.</param>
    /// <returns>Storage class order.</returns>
    private static int Rank(object? value) => value switch
    {
        null => 0,
        string => TextRank,
        byte[] => BlobRank,
        _ => 1,
    };

    /// <summary>Compares only terms common to the two prefixes.</summary>
    /// <param name="left">Left prefix or record.</param>
    /// <param name="right">Right prefix.</param>
    /// <returns>Ordering in physical index direction.</returns>
    private int Compare(IReadOnlyList<object?> left, object?[] right)
    {
        var count = Math.Min(left.Count, right.Length);
        for (var i = 0; i < count; i++)
        {
            var term = _terms[i];
            var order = CompareField(left[i], right[i], term.Collation);
            if (order != 0)
            {
                return term.Descending ? -Math.Sign(order) : order;
            }
        }

        return 0;
    }

    /// <summary>Orders two storage values without applying column affinity.</summary>
    /// <param name="left">Left component.</param>
    /// <param name="right">Right component.</param>
    /// <param name="collation">Effective text collation.</param>
    /// <returns>Ascending storage order.</returns>
    private int CompareField(object? left, object? right, string collation) => (left, right) switch
    {
        (long x, long y) => x.CompareTo(y),
        (long x, double y) => SqliteSeekNumber.Compare(x, y),
        (double x, long y) => -SqliteSeekNumber.Compare(y, x),
        (double x, double y) => x.CompareTo(y),
        (string x, string y) => SqliteSeekText.Compare(x, y, collation, _encoding),
        (byte[] x, byte[] y) => x.AsSpan().SequenceCompareTo(y),
        _ => Rank(left) - Rank(right),
    };
}
