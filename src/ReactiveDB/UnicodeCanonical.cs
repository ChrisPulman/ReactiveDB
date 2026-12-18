// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Managed Unicode 17 canonical normalization independent of globalization mode.</summary>
internal static class UnicodeCanonical
{
    /// <summary>Returns canonical decomposition.</summary>
    /// <param name="text">Well formed UTF-16 text.</param>
    /// <returns>NFD text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Decompose(string text) => Normalize(text, false);

    /// <summary>Returns canonical composition.</summary>
    /// <param name="text">Well formed UTF-16 text.</param>
    /// <returns>NFC text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Compose(string text) => Normalize(text, true);

    /// <summary>Normalizes validated scalar values with stable canonical ordering.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="compose">Whether to compose.</param>
    /// <returns>Normalized text.</returns>
    /// <exception cref="ArgumentException">Input contains malformed UTF-16.</exception>
    private static string Normalize(string text, bool compose)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Ascii.IsValid(text))
        {
            return text;
        }

        List<int> scalars =
#if NET11_0_OR_GREATER
            [with(capacity: text.Length)];
#else
            new(text.Length);
#endif
        var position = 0;
        while (position < text.Length)
        {
            var status = Rune.DecodeFromUtf16(text.AsSpan(position), out var rune, out var consumed);
            if (status != System.Buffers.OperationStatus.Done)
            {
                throw new ArgumentException("Text contains invalid UTF-16.", nameof(text));
            }

            Expand(rune.Value, scalars);
            position += consumed;
        }

        Order(scalars);

        var result = ComposeScalars(scalars, compose);

        var builder = new StringBuilder(text.Length);
        foreach (var scalar in result)
        {
            _ = builder.Append(new Rune(scalar));
        }

        return builder.ToString();
    }

    /// <summary>Orders canonical combining sequences.</summary>
    /// <param name="scalars">Expanded scalars.</param>
    private static void Order(List<int> scalars)
    {
        // Stable sorting by class and original position bounds even adversarial sequences to O(n log n).
        var start = 0;
        while (start < scalars.Count)
        {
            var end = start + 1;
            while (end < scalars.Count && Class(scalars[end]) != 0)
            {
                end++;
            }

            var offset = Class(scalars[start]) == 0 ? start + 1 : start;
            var previous = 0;
            var sorted = true;
            for (var index = offset; index < end; index++)
            {
                var current = Class(scalars[index]);
                sorted &= previous <= current;
                previous = current;
            }

            if (sorted)
            {
                start = end;
                continue;
            }

            var ordered = new (int Value, int Index)[end - offset];
            for (var index = 0; index < ordered.Length; index++)
            {
                ordered[index] = (scalars[offset + index], index);
            }

            Array.Sort(ordered, static (left, right) =>
            {
                var difference = Class(left.Value).CompareTo(Class(right.Value));
                return difference != 0 ? difference : left.Index.CompareTo(right.Index);
            });
            for (var index = 0; index < ordered.Length; index++)
            {
                scalars[offset + index] = ordered[index].Value;
            }

            start = end;
        }
    }

    /// <summary>Composes ordered scalars.</summary>
    /// <param name="scalars">Ordered scalars.</param>
    /// <param name="compose">Whether to compose.</param>
    /// <returns>Result scalars.</returns>
    private static List<int> ComposeScalars(List<int> scalars, bool compose)
    {
        var written = 0;
        var starter = -1;
        var previousClass = 0;
        for (var read = 0; read < scalars.Count; read++)
        {
            var scalar = scalars[read];
            var currentClass = Class(scalar);
            var combined = compose && starter >= 0 && (previousClass == 0 || previousClass < currentClass) ? Pair(scalars[starter], scalar) : -1;
            if (combined >= 0)
            {
                scalars[starter] = combined;
            }
            else
            {
                if (currentClass == 0)
                {
                    starter = written;
                }

                scalars[written] = scalar;
                written++;
                previousClass = currentClass;
            }
        }

        scalars.RemoveRange(written, scalars.Count - written);
        return scalars;
    }

    /// <summary>Looks up a canonical combining class.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <returns>Combining class.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Class(int scalar) => UnicodeCanonicalData.Classes.GetValueOrDefault(scalar);

    /// <summary>Recursively expands canonical mappings and Hangul syllables.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <param name="result">Output scalars.</param>
    private static void Expand(int scalar, List<int> result)
    {
        const int syllableBase = 0xAC00;
        const int syllableCount = 11_172;
        const int trailingCount = 28;
        const int blockCount = 588;
        var syllable = scalar - syllableBase;
        if (syllable is >= 0 and < syllableCount)
        {
            result.Add(0x1100 + (syllable / blockCount));
            result.Add(0x1161 + ((syllable % blockCount) / trailingCount));
            if (syllable % trailingCount != 0)
            {
                result.Add(0x11A7 + (syllable % trailingCount));
            }
        }
        else if (UnicodeCanonicalData.Decompositions.TryGetValue(scalar, out var mapping))
        {
            foreach (var part in mapping)
            {
                Expand(part, result);
            }
        }
        else
        {
            result.Add(scalar);
        }
    }

    /// <summary>Composes a canonical pair including algorithmic Hangul.</summary>
    /// <param name="first">Starter.</param>
    /// <param name="second">Next scalar.</param>
    /// <returns>Composite or negative one.</returns>
    private static int Pair(int first, int second)
    {
        const int vowelCount = 21;
        const int trailingCount = 28;
        if (first is >= 0x1100 and < 0x1113 && second is >= 0x1161 and < 0x1176)
        {
            return 0xAC00 + (((((first - 0x1100) * vowelCount) + second) - 0x1161) * trailingCount);
        }

        return first is >= 0xAC00 and < 0xD7A4 && (first - 0xAC00) % trailingCount == 0 && second is > 0x11A7 and < 0x11C3
            ? first + second - 0x11A7
            : UnicodeCanonicalData.Compositions.GetValueOrDefault(((long)first << 21) | (uint)second, -1);
    }
}
