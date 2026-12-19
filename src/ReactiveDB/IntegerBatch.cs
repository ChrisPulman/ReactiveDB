// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A borrowed integer column with optional physical validity and logical selection.</summary>
/// <remarks>Keep the backing buffers stable while using the batch. The default value represents an empty batch.</remarks>
/// <remarks>Backing memory must remain stable until processing completes.</remarks>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
public readonly record struct IntegerBatch
{
    /// <summary>Number of validity bits per word.</summary>
    internal const int BitsPerWord = 64;

    /// <summary>Initializes a new instance of the <see cref="IntegerBatch"/> struct.</summary>
    /// <param name="values">Physical integer values.</param>
    /// <param name="validity">Optional bitset; set bits identify non-null physical values.</param>
    /// <param name="selection">Optional physical indices; a present empty memory selects no values.</param>
    /// <exception cref="ArgumentException">The validity mask is too short.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A selected index is outside the values.</exception>
    public IntegerBatch(ReadOnlyMemory<int> values, ReadOnlyMemory<ulong>? validity, ReadOnlyMemory<int>? selection)
    {
        if (validity is { } mask && mask.Length < ((long)values.Length + BitsPerWord - 1) / BitsPerWord)
        {
            throw new ArgumentException("The validity mask must cover every physical value.", nameof(validity));
        }

        if (selection is { } indices)
        {
            foreach (var index in indices.Span)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(selection));
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, values.Length, nameof(selection));
            }
        }

        Values = values;
        Validity = validity;
        Selection = selection;
    }

    /// <summary>Gets the borrowed physical values.</summary>
    public ReadOnlyMemory<int> Values { get; }

    /// <summary>Gets the optional physical validity bitset.</summary>
    public ReadOnlyMemory<ulong>? Validity { get; }

    /// <summary>Gets the optional logical selection, including repeated indices.</summary>
    public ReadOnlyMemory<int>? Selection { get; }

    /// <summary>Gets the number of logical lanes, including null lanes.</summary>
    public int Count => Selection?.Length ?? Values.Length;
}
