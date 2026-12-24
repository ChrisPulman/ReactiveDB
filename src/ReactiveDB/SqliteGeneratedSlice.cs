// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates SQLite substring operations without allocating character arrays.</summary>
internal static class SqliteGeneratedSlice
{
    /// <summary>Minimum function arity and ordinal of the optional length.</summary>
    private const int MinimumArguments = 2;

    /// <summary>Arity with an explicit length.</summary>
    private const int MaximumArguments = 3;

    /// <summary>Boxed standard SQLite length limit used when the count is omitted.</summary>
    private static readonly object DefaultLength = 1_000_000_000L;

    /// <summary>Binds a two or three operand substring operation.</summary>
    /// <param name="arguments">Value, integer position and optional integer length readers.</param>
    /// <returns>The row evaluator.</returns>
    /// <exception cref="InvalidDataException">An operand or argument count is unsupported.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(Func<SqliteLogicalRow, object?>[] arguments)
    {
        if (arguments.Length is not (MinimumArguments or MaximumArguments))
        {
            throw new InvalidDataException("Unsupported SQLite substring argument count.");
        }

        return arguments.Length == MaximumArguments
            ? row => Apply(arguments[0](row), arguments[1](row), arguments[MinimumArguments](row))
            : row => Apply(arguments[0](row), arguments[1](row), DefaultLength);
    }

    /// <summary>Evaluates the supported SQLite storage classes.</summary>
    /// <param name="value">Text or binary source.</param>
    /// <param name="position">Integer position.</param>
    /// <param name="length">Integer length.</param>
    /// <returns>The sliced value.</returns>
    /// <exception cref="InvalidDataException">An operand type is unsupported.</exception>
    private static object? Apply(object? value, object? position, object? length)
    {
        if (value is null || position is null || length is null)
        {
            return null;
        }

        if (position is not long start || length is not long count)
        {
            throw new InvalidDataException("SQLite substring requires integer offsets.");
        }

        if (value is string text)
        {
            return SliceText(text, start, count);
        }

        var bytes = value switch
        {
            byte[] array => new ReadOnlySpan<byte>(array),
            Blob blob => blob.Bytes,
            _ => throw new InvalidDataException("Unsupported SQLite substring value."),
        };
        if (bytes.IsEmpty)
        {
            return null;
        }

        Normalize(ref start, ref count, bytes.Length);
        if (start >= bytes.Length)
        {
            start = 0;
            count = 0;
        }
        else
        {
            count = Math.Min(count, bytes.Length - start);
        }

        return bytes.Slice((int)start, (int)count).ToArray();
    }

    /// <summary>Slices text using scalar positions before its first zero character.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="start">Signed position.</param>
    /// <param name="count">Signed length.</param>
    /// <returns>Sliced text.</returns>
    private static string SliceText(string text, long start, long count)
    {
        var characters = 0;
        if (start < 0)
        {
            for (var index = 0; index < text.Length && text[index] != '\0'; characters++)
            {
                Advance(text, ref index);
            }
        }

        Normalize(ref start, ref count, characters);
        var first = Skip(text, 0, start);
        var end = Skip(text, first, count);
        return text.Substring(first, end - first);
    }

    /// <summary>Skips Unicode scalars until the requested count or SQLite text terminator.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="index">Starting UTF-16 offset.</param>
    /// <param name="count">Number of scalars.</param>
    /// <returns>Ending UTF-16 offset.</returns>
    private static int Skip(string text, int index, long count)
    {
        while (count > 0 && index < text.Length && text[index] != '\0')
        {
            Advance(text, ref index);
            count--;
        }

        return index;
    }

    /// <summary>Normalizes signed SQLite positions without overflowing at integer boundaries.</summary>
    /// <param name="start">Position, changed to a zero based index.</param>
    /// <param name="count">Length, changed to a nonnegative length.</param>
    /// <param name="size">Source length for negative positions.</param>
    private static void Normalize(ref long start, ref long count, int size)
    {
        if (start < 0)
        {
            start += size;
            if (start < 0)
            {
                if (count < 0)
                {
                    count = 0;
                }
                else
                {
                    count += start;
                }

                start = 0;
            }
        }
        else if (start > 0)
        {
            start--;
        }
        else if (count > 0)
        {
            count--;
        }

        if (count >= 0)
        {
            return;
        }

        count = count < -start ? start : -count;
        start -= count;
    }

    /// <summary>Moves over one Unicode scalar without allocating an enumerator.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="index">UTF-16 offset advanced past the scalar.</param>
    private static void Advance(string text, ref int index)
    {
        var first = text[index];
        index++;
        if (char.IsHighSurrogate(first) && index < text.Length && char.IsLowSurrogate(text[index]))
        {
            index++;
        }
    }
}
