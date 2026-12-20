// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Produces ordered selections for ordinal SQL text equality predicates.</summary>
internal static class SqlOrdinalTextSelection
{
    /// <summary>Filters text lanes while preserving SQL unknown semantics for nulls.</summary>
    /// <param name="values">Text lanes; null denotes SQL NULL.</param>
    /// <param name="constant">Constant operand; null produces no true comparisons.</param>
    /// <param name="equal">Whether to select equal rather than unequal values.</param>
    /// <param name="input">Optional ascending candidate selection.</param>
    /// <param name="destination">Receives physical lane indices.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Selected lane count.</returns>
    /// <exception cref="ArgumentException">The destination is too short or candidates are invalid.</exception>
    internal static int Filter(ReadOnlySpan<string?> values, string? constant, bool equal, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var length = input?.Length ?? values.Length;
        if (destination.Length < length)
        {
            throw new ArgumentException("The destination must accommodate every candidate lane.", nameof(destination));
        }

        var candidates = input.GetValueOrDefault().Span;
        Validate(candidates, values.Length);

        if (constant is null)
        {
            return 0;
        }

        var count = 0;
        for (var i = 0; i < length; i++)
        {
            VectorOperators.CheckChunk(i, token);

            var row = input.HasValue ? candidates[i] : i;
            if (values[row] is not { } value || string.Equals(value, constant, StringComparison.Ordinal) != equal)
            {
                continue;
            }

            destination[count] = row;
            count++;
        }

        return count;
    }

    /// <summary>Validates ascending candidate lanes.</summary>
    /// <param name="candidates">Physical row indices.</param>
    /// <param name="length">Text lane count.</param>
    /// <exception cref="ArgumentException">Candidates are out of range or unordered.</exception>
    private static void Validate(ReadOnlySpan<int> candidates, int length)
    {
        var previous = -1;
        for (var i = 0; i < candidates.Length; i++)
        {
            var row = candidates[i];
            if ((uint)row >= (uint)length || row <= previous)
            {
                throw new ArgumentException("Candidates must be distinct ascending lane indices.", nameof(candidates));
            }

            previous = row;
        }
    }
}
