// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Produces ordered selections for binary SQL text comparisons.</summary>
internal static class SqlOrdinalTextSelection
{
    /// <summary>Filters text lanes using the same binary ordering as row SQL evaluation.</summary>
    /// <param name="values">Text lanes; null denotes SQL NULL.</param>
    /// <param name="constant">Constant operand; null produces no true comparisons.</param>
    /// <param name="comparison">Column-versus-constant comparison.</param>
    /// <param name="input">Optional ascending candidate selection.</param>
    /// <param name="destination">Receives physical lane indices.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <param name="second">Optional second comparison on the same lane.</param>
    /// <returns>Selected lane count.</returns>
    /// <exception cref="ArgumentException">The destination is too short or candidates are invalid.</exception>
    internal static int Filter(
        ReadOnlySpan<string?> values,
        string? constant,
        VectorComparison comparison,
        ReadOnlyMemory<int>? input,
        Span<int> destination,
        CancellationToken token,
        (string Text, VectorComparison Operation)? second = null)
    {
        token.ThrowIfCancellationRequested();
        var length = input?.Length ?? values.Length;
        if (destination.Length < length)
        {
            throw new ArgumentException("The destination must accommodate every candidate lane.", nameof(destination));
        }

        var candidates = input.GetValueOrDefault().Span;
        Validate(candidates, values.Length);

        return constant is null ? 0 : Select(values, (constant, comparison), second, input, destination, token);
    }

    /// <summary>Checks both bounds while the lane is available.</summary>
    /// <param name="values">Input text.</param>
    /// <param name="first">Required comparison.</param>
    /// <param name="second">Optional additional comparison.</param>
    /// <param name="input">Selected positions.</param>
    /// <param name="destination">Matching positions.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Matching lane count.</returns>
    private static int Select(
        ReadOnlySpan<string?> values,
        (string Text, VectorComparison Operation) first,
        (string Text, VectorComparison Operation)? second,
        ReadOnlyMemory<int>? input,
        Span<int> destination,
        CancellationToken token)
    {
        var length = input?.Length ?? values.Length;
        var candidates = input.GetValueOrDefault().Span;
        var count = 0;
        for (var i = 0; i < length; i++)
        {
            VectorOperators.CheckChunk(i, token);

            var row = input.HasValue ? candidates[i] : i;
            if (values[row] is not { } value || !Matches(value, first.Text, first.Operation)
                || (second is { } bound && !Matches(value, bound.Text, bound.Operation)))
            {
                continue;
            }

            destination[count] = row;
            count++;
        }

        return count;
    }

    /// <summary>Applies a comparison to the scalar SQL ordering result.</summary>
    /// <param name="value">Non-null text lane.</param>
    /// <param name="constant">Comparison target.</param>
    /// <param name="comparison">Requested operation.</param>
    /// <returns>Whether the non-null comparison is true.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown comparison.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Matches(string value, string constant, VectorComparison comparison) => comparison switch
    {
        VectorComparison.Equal => string.Equals(value, constant, StringComparison.Ordinal),
        VectorComparison.NotEqual => !string.Equals(value, constant, StringComparison.Ordinal),
        VectorComparison.Less => SqlComparison.CompareText(value, constant) < 0,
        VectorComparison.LessOrEqual => SqlComparison.CompareText(value, constant) <= 0,
        VectorComparison.Greater => SqlComparison.CompareText(value, constant) > 0,
        VectorComparison.GreaterOrEqual => SqlComparison.CompareText(value, constant) >= 0,
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };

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
