// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Unicode-aware text padding, repetition and character translation.</summary>
internal static class SqlTextPadding
{
    /// <summary>Repeat function identifier.</summary>
    private const string RepeatName = "REPEAT";

    /// <summary>Largest string length the runtime can allocate.</summary>
    private const int MaximumTextLength = 0x3FFF_FFDF;

    /// <summary>Binds supported text functions.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Bound function or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "TO_BASE")
        {
            return SqlToBase.Bind(args);
        }

        if (name == "BAR")
        {
            return SqlBar.Bind(args);
        }

        if (name is not ("LPAD" or "RPAD" or RepeatName or "TRANSLATE"))
        {
            return SqlTextTrim.Bind(name, args);
        }

        const int triple = 3;
        const int pair = 2;
        if (args.Count != (name == RepeatName ? pair : triple))
        {
            throw new FormatException("Invalid text function arity.");
        }

        return row =>
        {
            var a = args[0](row);
            var b = args[1](row);
            var c = args.Count == triple ? args[2](row) : string.Empty;
            return a is null || b is null || c is null ? null : Evaluate(name, a, b, c);
        };
    }

    /// <summary>Adds one formatted field to a result, unless the query is cancelled or the text becomes too long.</summary>
    /// <param name="output">Completed part of the result.</param>
    /// <param name="field">Next field.</param>
    internal static void Append(StringBuilder output, string field)
    {
        SqlQueryScope.Check();
        _ = ResultLength((long)output.Length + field.Length, MaximumTextLength);
        _ = output.Append(field);
    }

    /// <summary>Dispatches text operations.</summary>
    /// <param name="name">Operation.</param>
    /// <param name="input">Input.</param>
    /// <param name="second">Count or source characters.</param>
    /// <param name="third">Padding or translated characters.</param>
    /// <returns>Result.</returns>
    private static object Evaluate(string name, object input, object second, object third)
    {
        if (name == RepeatName)
        {
            return RepeatValue(input, Convert.ToInt64(second, CultureInfo.InvariantCulture));
        }

        var text = SqlMath.Text(input)!;
        if (name == "TRANSLATE")
        {
            return Translate(text, SqlMath.Text(second)!, SqlMath.Text(third)!);
        }

        var count = Math.Max(0, Convert.ToInt32(second, CultureInfo.InvariantCulture));
        return Pad(text, count, SqlMath.Text(third)!, name == "LPAD");
    }

    /// <summary>Repeats text, blobs or list elements.</summary>
    /// <param name="input">Input.</param>
    /// <param name="count">Copy count.</param>
    /// <returns>Detached repeated value.</returns>
    private static object RepeatValue(object input, long count)
    {
        count = Math.Max(0, count);
        if (input is Blob or byte[])
        {
            var bytes = SqlBlob.Bytes(input);
            return RepeatBytes(bytes, count);
        }

        if (input is IList list)
        {
            var result = new object?[ResultLength(checked(list.Count * count), Array.MaxLength)];
            for (var offset = 0; offset < result.Length; offset += list.Count)
            {
                list.CopyTo(result, offset);
            }

            return Array.AsReadOnly(result);
        }

        return Repeat(SqlMath.Text(input)!, count);
    }

    /// <summary>Repeats binary contents.</summary>
    /// <param name="bytes">Input.</param>
    /// <param name="count">Copies.</param>
    /// <returns>Immutable binary result.</returns>
    private static Blob RepeatBytes(ReadOnlySpan<byte> bytes, long count)
    {
        var result = new byte[ResultLength(checked(bytes.Length * count), Array.MaxLength)];
        for (var offset = 0; offset < result.Length; offset += bytes.Length)
        {
            bytes.CopyTo(result.AsSpan(offset));
        }

        return new(result);
    }

    /// <summary>Repeats a string into one allocation.</summary>
    /// <param name="text">Input.</param>
    /// <param name="count">Copies.</param>
    /// <returns>Repeated text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Repeat(string text, long count) => string.Create(ResultLength(checked(text.Length * count), MaximumTextLength), text, static (output, input) =>
    {
        for (var index = 0; index < output.Length; index += input.Length)
        {
            input.AsSpan().CopyTo(output[index..]);
        }
    });

    /// <summary>Pads or truncates by Unicode scalar count.</summary>
    /// <param name="text">Input.</param>
    /// <param name="count">Target count.</param>
    /// <param name="padding">Repeated pad sequence.</param>
    /// <param name="left">Pad at left.</param>
    /// <returns>Result.</returns>
    /// <exception cref="FormatException">Empty padding when expansion is required.</exception>
    private static string Pad(string text, int count, string padding, bool left)
    {
        var length = Prefix(text, count, out var kept);
        if (kept == count)
        {
            return text[..length];
        }

        if (padding.Length == 0)
        {
            throw new FormatException("Padding must not be empty.");
        }

        var missing = count - kept;
        var cycleUnits = Prefix(padding, missing, out var cycle);
        var remainder = Prefix(padding, missing % cycle, out _);
        var units = checked(((missing / cycle) * cycleUnits) + remainder);
        return string.Create(ResultLength((long)text.Length + units, MaximumTextLength), (text, padding, left, units), static (output, state) =>
        {
            state.text.CopyTo(state.left ? output[state.units..] : output);
            var fill = state.left ? output[..state.units] : output[state.text.Length..];
            while (!fill.IsEmpty)
            {
                var size = Math.Min(fill.Length, state.padding.Length);
                state.padding.AsSpan(0, size).CopyTo(fill);
                fill = fill[size..];
            }
        });
    }

    /// <summary>Rejects results larger than the runtime can allocate before any allocation is attempted.</summary>
    /// <param name="length">Requested element count.</param>
    /// <param name="maximum">Runtime allocation limit for the result kind.</param>
    /// <returns>The allocatable length.</returns>
    /// <exception cref="OverflowException">The result exceeds the runtime limit.</exception>
    private static int ResultLength(long length, int maximum) =>
        length > maximum ? throw new OverflowException("The result exceeds the maximum supported length.") : (int)length;

    /// <summary>Measures a prefix in UTF-16 code units without splitting surrogate pairs.</summary>
    /// <param name="value">Input text.</param>
    /// <param name="limit">Maximum scalar count.</param>
    /// <param name="count">Scalars consumed.</param>
    /// <returns>Code units consumed.</returns>
    private static int Prefix(string value, int limit, out int count)
    {
        count = 0;
        var length = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (count == limit)
            {
                break;
            }

            count++;
            length += rune.Utf16SequenceLength;
        }

        return length;
    }

    /// <summary>Maps first occurrences of source characters and removes excess source characters.</summary>
    /// <param name="text">Input.</param>
    /// <param name="from">Source characters.</param>
    /// <param name="to">Destination characters.</param>
    /// <returns>Translated text.</returns>
    private static string Translate(string text, string from, string to)
    {
        var source = Runes(from);
        var target = Runes(to);
        var output = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var index = source.IndexOf(rune);
            if (index < 0)
            {
                Append(output, rune);
            }
            else if (index < target.Count)
            {
                Append(output, target[index]);
            }
        }

        return output.ToString();
    }

    /// <summary>Appends a scalar without allocating a temporary string.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="rune">Scalar.</param>
    private static void Append(StringBuilder output, Rune rune)
    {
        const int maximumUnits = 2;
        Span<char> buffer = stackalloc char[maximumUnits];
        var count = rune.EncodeToUtf16(buffer);
        _ = output.Append(buffer[..count]);
    }

    /// <summary>Materializes Unicode scalar values.</summary>
    /// <param name="text">Input.</param>
    /// <returns>Scalars.</returns>
    private static List<Rune> Runes(string text)
    {
        var result = new List<Rune>(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            result.Add(rune);
        }

        return result;
    }
}
