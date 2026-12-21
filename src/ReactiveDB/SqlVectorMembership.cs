// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Probes reusable typed literal sets for SQL IN and NOT IN predicates.</summary>
/// <param name="negated">Whether the predicate is NOT IN.</param>
internal sealed class SqlVectorMembership(bool negated)
{
    /// <summary>Integral literals normalized to BIGINT.</summary>
    private HashSet<long>? _integers;

    /// <summary>Ordinal text literals, when present.</summary>
    private HashSet<string>? _texts;

    /// <summary>SQL numeric equality probes for DOUBLE inputs.</summary>
    private SqlDoubleMembership? _doubles;

    /// <summary>Whether a null literal makes unmatched membership unknown.</summary>
    private bool _null;

    /// <summary>Adds a normalized integral literal.</summary>
    /// <param name="value">Literal value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(long value) => _ = (_integers ??= []).Add(value);

    /// <summary>Adds an ordinal text literal.</summary>
    /// <param name="value">Literal value.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(string value) => _ = (_texts ??= []).Add(value);

    /// <summary>Adds a numeric literal using SQL DOUBLE comparison rules.</summary>
    /// <param name="value">Non-null numeric literal.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddDouble(object value) => (_doubles ??= new()).Add(value);

    /// <summary>Records a SQL null literal.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddNull() => _null = true;

    /// <summary>Selects non-null lanes whose SQL membership predicate is true.</summary>
    /// <param name="scan">Current typed scan batch.</param>
    /// <param name="slot">Input column slot.</param>
    /// <param name="input">Optional candidate physical row indices.</param>
    /// <param name="destination">Selected physical row indices.</param>
    /// <param name="token">Cancellation checked between chunks.</param>
    /// <returns>Selected row count.</returns>
    internal int Filter(SqlVectorizedScan scan, int slot, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((negated && _null) || (_null && _integers is null && _texts is null && _doubles is null))
        {
            return 0;
        }

        if (_texts is not null)
        {
            return FilterText(scan.Texts(slot), input, destination, token);
        }

        return _doubles is not null
            ? FilterDouble(new(scan.Doubles(slot), input), input, destination, token)
            : FilterInteger(new(scan.Integers(slot), input), input, destination, token);
    }

    /// <summary>Probes selected integral lanes without boxing.</summary>
    /// <param name="values">Selected input lanes.</param>
    /// <param name="input">Optional physical selection.</param>
    /// <param name="destination">Matching physical rows.</param>
    /// <param name="token">Chunk cancellation.</param>
    /// <returns>Match count.</returns>
    private int FilterInteger(in VectorBatch<long> values, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        var count = 0;
        var candidates = input.GetValueOrDefault().Span;
        for (var index = 0; index < values.Count; index++)
        {
            VectorOperators.CheckChunk(index, token);
            if (!values.TryRead(index, out var value) || _integers!.Contains(value) == negated)
            {
                continue;
            }

            destination[count] = input.HasValue ? candidates[index] : index;
            count++;
        }

        return count;
    }

    /// <summary>Probes selected DOUBLE lanes without boxing.</summary>
    /// <param name="values">Selected input lanes.</param>
    /// <param name="input">Optional physical selection.</param>
    /// <param name="destination">Matching physical rows.</param>
    /// <param name="token">Chunk cancellation.</param>
    /// <returns>Match count.</returns>
    private int FilterDouble(in VectorBatch<double> values, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        var count = 0;
        var candidates = input.GetValueOrDefault().Span;
        for (var index = 0; index < values.Count; index++)
        {
            VectorOperators.CheckChunk(index, token);
            if (!values.TryRead(index, out var value) || _doubles!.Contains(value) == negated)
            {
                continue;
            }

            destination[count] = input.HasValue ? candidates[index] : index;
            count++;
        }

        return count;
    }

    /// <summary>Probes selected text lanes using ordinal equality.</summary>
    /// <param name="values">Physical nullable input lanes.</param>
    /// <param name="input">Optional physical selection.</param>
    /// <param name="destination">Matching physical rows.</param>
    /// <param name="token">Chunk cancellation.</param>
    /// <returns>Match count.</returns>
    private int FilterText(ReadOnlySpan<string?> values, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        var count = 0;
        var candidates = input.GetValueOrDefault().Span;
        var length = input.HasValue ? candidates.Length : values.Length;
        for (var index = 0; index < length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = input.HasValue ? candidates[index] : index;
            if (values[row] is not { } value || _texts!.Contains(value) == negated)
            {
                continue;
            }

            destination[count] = row;
            count++;
        }

        return count;
    }
}
