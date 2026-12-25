// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.UI.Data;

/// <summary>Estimates how much memory the rows of a database file need from small parts of the file. Many short values need much more than few long texts.</summary>
internal static class MemoryDensity
{
    /// <summary>Highest memory while a database opens for each byte that it needs afterwards, measured in the application between 1.0 and 1.3.</summary>
    internal const double Peak = 1.4;

    /// <summary>Length of a part.</summary>
    private const int PartLength = 128 * 1024;

    /// <summary>Number of parts, spread over the file.</summary>
    private const int PartCount = 8;

    /// <summary>Measured memory of a row beside its values.</summary>
    private const double RowBytes = 157;

    /// <summary>Measured memory of a number, time or logical value, and of a text without its characters.</summary>
    private const double ValueBytes = 45;

    /// <summary>Measured memory of a character.</summary>
    private const double CharacterBytes = 3.4;

    /// <summary>Characters of numbers and times.</summary>
    private static readonly SearchValues<byte> NumberBytes = SearchValues.Create("0123456789+-.:, TZE"u8);

    /// <summary>Estimates the memory for each byte of a file.</summary>
    /// <param name="path">Database file or file of its change log.</param>
    /// <returns>Bytes in memory for each byte in the file, or zero for an empty file.</returns>
    internal static double Measure(string path)
    {
        using var stream = TableFiles.OpenShared(path);
        var buffer = new byte[PartLength];
        var memory = 0D;
        var total = 0L;
        for (var part = 0; part < PartCount; part++)
        {
            stream.Position = Math.Max(stream.Position, stream.Length / PartCount * part);
            var length = stream.ReadAtLeast(buffer, buffer.Length, false);
            memory += Weigh(buffer.AsSpan(0, length));
            total += length;
        }

        return total == 0 ? 0 : memory / total;
    }

    /// <summary>Estimates the memory of a part.</summary>
    /// <param name="text">JSON, which can start and end inside a value.</param>
    /// <returns>Bytes in memory.</returns>
    private static double Weigh(ReadOnlySpan<byte> text)
    {
        // Values can only be recognized between two rows. A part without a second row belongs to a long text.
        var start = text.IndexOf("],["u8);
        start = start < 0 ? text.IndexOf("},{"u8) : start;
        if (start < 0)
        {
            return text.Length * CharacterBytes;
        }

        var memory = start * CharacterBytes;
        text = text[start..];
        for (var quote = text.IndexOf((byte)'"'); quote >= 0; quote = text.IndexOf((byte)'"'))
        {
            memory += (text[..quote].Count((byte)'[') + text[..quote].Count((byte)'{')) * RowBytes;
            text = text[(quote + 1)..];
            var value = text[..Length(text)];
            memory += ValueBytes + (value.ContainsAnyExcept(NumberBytes) ? value.Length * CharacterBytes : 0);
            text = text[Math.Min(text.Length, value.Length + 1)..];
        }

        return memory;
    }

    /// <summary>Finds the end of a value.</summary>
    /// <param name="text">JSON after the first quote.</param>
    /// <returns>Length of the value.</returns>
    private static int Length(ReadOnlySpan<byte> text)
    {
        var length = 0;
        while (length < text.Length)
        {
            var quote = text[length..].IndexOf((byte)'"');
            if (quote < 0)
            {
                return text.Length;
            }

            length += quote;
            var escapes = length - text[..length].TrimEnd((byte)'\\').Length;
            if (int.IsEvenInteger(escapes))
            {
                return length;
            }

            length++;
        }

        return length;
    }
}
