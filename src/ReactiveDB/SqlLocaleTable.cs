// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Collation elements of one locale from the CLDR data compiled into the library.</summary>
/// <remarks>
/// <c>Generated/Collations.generated.bin</c> is produced by <c>scripts/GenerateCollationData.cs</c>; <c>CollationCompiler</c> documents its layout.
/// Host locale data is never consulted. Scalars outside the embedded scripts use the implicit weights of the Unicode collation algorithm.
/// </remarks>
internal sealed class SqlLocaleTable
{
    /// <summary>Position of the primary weight in a packed element.</summary>
    internal const int PrimaryShift = 16;

    /// <summary>Position of the secondary weight in a packed element.</summary>
    internal const int SecondaryShift = 8;

    /// <summary>Manifest name of the embedded table.</summary>
    private const string Resource = "ReactiveDB.Collations";

    /// <summary>First table value that refers to a sequence instead of holding one element.</summary>
    private const uint Reference = 0xFFFF_0000;

    /// <summary>Table value of a scalar without root data.</summary>
    private const uint Unlisted = uint.MaxValue;

    /// <summary>Distance between root primary weights.</summary>
    private const uint PrimaryStep = 8;

    /// <summary>Scalars in one page.</summary>
    private const int PageLength = 256;

    /// <summary>Pages of the first two planes.</summary>
    private const int DirectPages = 512;

    /// <summary>Total pages, including the tags and variation selectors of plane 14.</summary>
    private const int PageCount = DirectPages + 2;

    /// <summary>First page of plane 14.</summary>
    private const int SelectorPage = 0xE00;

    /// <summary>Unicode 16 ideographs and siniform scripts with their first primary weight and the scalar where their offsets start.</summary>
    private static readonly (int First, int Last, uint Lead, int Origin)[] ImplicitGroups =
    [
        (0x4E00, 0x9FFF, 0xFB40, 0),
        (0xFA0E, 0xFA0F, 0xFB40, 0),
        (0xFA11, 0xFA11, 0xFB40, 0),
        (0xFA13, 0xFA14, 0xFB40, 0),
        (0xFA1F, 0xFA1F, 0xFB40, 0),
        (0xFA21, 0xFA21, 0xFB40, 0),
        (0xFA23, 0xFA24, 0xFB40, 0),
        (0xFA27, 0xFA29, 0xFB40, 0),
        (0x3400, 0x4DBF, 0xFB80, 0),
        (0x20000, 0x2A6DF, 0xFB80, 0),
        (0x2A700, 0x2B739, 0xFB80, 0),
        (0x2B740, 0x2B81D, 0xFB80, 0),
        (0x2B820, 0x2CEA1, 0xFB80, 0),
        (0x2CEB0, 0x2EBE0, 0xFB80, 0),
        (0x2EBF0, 0x2EE5D, 0xFB80, 0),
        (0x30000, 0x3134A, 0xFB80, 0),
        (0x31350, 0x323AF, 0xFB80, 0),
        (0x17000, 0x18AFF, 0xFB00, 0x17000),
        (0x18D00, 0x18D8F, 0xFB00, 0x17000),
        (0x1B170, 0x1B2FF, 0xFB01, 0x1B170),
        (0x18B00, 0x18CFF, 0xFB02, 0x18B00),
    ];

    /// <summary>Tables by locale, decoded when a query first uses one.</summary>
    private static readonly Lazy<Dictionary<string, SqlLocaleTable>> Tables = new(Load);

    /// <summary>Element or reference per scalar; pages can be shared with the root table.</summary>
    private readonly uint[]?[] _pages;

    /// <summary>Pages that must be copied before a change.</summary>
    private readonly uint[]?[] _shared;

    /// <summary>Expansions and contractions.</summary>
    private readonly List<Sequence> _sequences;

    /// <summary>Initializes a new instance of the <see cref="SqlLocaleTable"/> class.</summary>
    /// <param name="source">Table to extend, or null for an empty one.</param>
    /// <param name="upperFirst">Whether capital letters sort before small letters.</param>
    private SqlLocaleTable(SqlLocaleTable? source, bool upperFirst)
    {
        _shared = source is null ? new uint[]?[PageCount] : source._pages;
        _pages = [.. _shared];
        _sequences = source is null ? [] : [.. source._sequences];
        UpperFirst = upperFirst;
    }

    /// <summary>Gets a value indicating whether capital letters sort before small letters.</summary>
    internal bool UpperFirst { get; }

    /// <summary>Gets the table of a supported locale.</summary>
    /// <param name="locale">Canonical locale name.</param>
    /// <returns>Decoded table.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SqlLocaleTable Get(string locale) => Tables.Value[locale];

    /// <summary>Opens the embedded data.</summary>
    /// <returns>Readable resource stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Stream Open() => typeof(SqlLocaleTable).Assembly.GetManifestResourceStream(Resource)!;

    /// <summary>Appends the collation elements of a text.</summary>
    /// <param name="value">Any text; an unpaired surrogate counts as the replacement character.</param>
    /// <param name="output">Destination.</param>
    internal void Append(string value, ref SqlLocaleElements output)
    {
        var text = Normalize(value);
        var consumed = -1;
        var index = 0;
        while (index < text.Length)
        {
            var rune = Rune.GetRuneAt(text, index);
            var position = index;
            index += rune.Utf16SequenceLength;
            if (position == consumed)
            {
                continue;
            }

            var element = Find(rune.Value);
            if (element < Reference)
            {
                output.Add(element);
                continue;
            }

            if (element == Unlisted)
            {
                AppendImplicit(rune.Value, ref output);
                continue;
            }

            var sequence = _sequences[(int)(element - Reference)];
            output.Add(sequence.Match(text, index, ref consumed));
        }
    }

    /// <summary>Prepares canonically decomposed, well-formed text.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Decomposed text.</returns>
    private static string Normalize(string value)
    {
        // Encoding replaces every unpaired surrogate with the replacement character, as binary comparison does.
        var text = value.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') ? Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(value)) : value;
        return UnicodeCanonical.Decompose(text);
    }

    /// <summary>Appends weights derived from the scalar value.</summary>
    /// <param name="scalar">Scalar without root data.</param>
    /// <param name="output">Destination.</param>
    private static void AppendImplicit(int scalar, ref SqlLocaleElements output)
    {
        const uint common = 0x0204;
        const uint unassigned = 0xFBC0;
        const int offsetBits = 15;
        const uint offsetMask = 0x7FFF;
        const uint continuation = 0x8000;
        var (lead, first) = (unassigned, 0);
        foreach (var group in ImplicitGroups)
        {
            if (scalar < group.First || scalar > group.Last)
            {
                continue;
            }

            (lead, first) = (group.Lead, group.Origin);
            break;
        }

        var offset = (uint)(scalar - first);
        output.Add(((lead + (offset >> offsetBits)) << PrimaryShift) | common, ((offset & offsetMask) | continuation) << PrimaryShift);
    }

    /// <summary>Decodes all tables; locales without overrides share the root table.</summary>
    /// <returns>Tables by canonical locale name.</returns>
    private static Dictionary<string, SqlLocaleTable> Load()
    {
        using var stream = Open();
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        var input = new SequenceReader<byte>(new ReadOnlySequence<byte>(data));
        _ = input.TryAdvanceTo((byte)'\n');
        var root = new SqlLocaleTable(null, false);
        root.ReadRuns(ref input);
        root.ReadOverrides(ref input, Read(ref input));
        var count = Read(ref input);
        var tables = new Dictionary<string, SqlLocaleTable>(count, StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var length = Read(ref input);
            var name = Encoding.ASCII.GetString(input.UnreadSpan[..length]);
            input.Advance(length);
            var upperFirst = Read(ref input) != 0;
            var overrides = Read(ref input);
            var table = overrides == 0 ? root : new(root, upperFirst);
            table.ReadOverrides(ref input, overrides);
            tables.Add(name, table);
        }

        return tables;
    }

    /// <summary>Reads a variable-length integer.</summary>
    /// <param name="input">Table data.</param>
    /// <returns>Value; packed elements use the sign bit.</returns>
    private static int Read(ref SequenceReader<byte> input)
    {
        const int bits = 7;
        const int more = 0x80;
        var result = 0;
        var shift = 0;
        byte current;
        do
        {
            _ = input.TryRead(out current);
            result |= (current & (more - 1)) << shift;
            shift += bits;
        }
        while (current >= more);

        return result;
    }

    /// <summary>Reads the distinct secondary and tertiary weights.</summary>
    /// <param name="input">Table data.</param>
    /// <returns>Low halves of packed elements.</returns>
    private static uint[] ReadWeights(ref SequenceReader<byte> input)
    {
        var weights = new uint[Read(ref input)];
        foreach (ref var weight in weights.AsSpan())
        {
            _ = input.TryRead(out var secondary);
            _ = input.TryRead(out var tertiary);
            weight = ((uint)secondary << SecondaryShift) | tertiary;
        }

        return weights;
    }

    /// <summary>Reads one root element.</summary>
    /// <param name="input">Table data.</param>
    /// <param name="weights">Secondary and tertiary weights.</param>
    /// <param name="rank">Previous primary rank, updated to the current one.</param>
    /// <returns>Packed element.</returns>
    private static uint ReadElement(ref SequenceReader<byte> input, uint[] weights, ref int rank)
    {
        const uint firstAccent = 32U << SecondaryShift;
        var delta = Read(ref input);
        rank += (delta >> 1) ^ -(delta & 1);
        var pair = weights[Read(ref input)];
        return pair >= firstAccent ? pair : (((uint)rank * PrimaryStep) << PrimaryShift) | pair;
    }

    /// <summary>Maps a scalar to its page.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <returns>Page index, or an index past the last page.</returns>
    private static int Page(int scalar)
    {
        var page = scalar / PageLength;
        if (page < DirectPages)
        {
            return page;
        }

        return page < SelectorPage ? PageCount : page - SelectorPage + DirectPages;
    }

    /// <summary>Looks up one scalar.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <returns>Packed element, sequence reference or the unlisted marker.</returns>
    private uint Find(int scalar)
    {
        var page = Page(scalar);
        return page < PageCount && _pages[page] is { } values ? values[scalar % PageLength] : Unlisted;
    }

    /// <summary>Stores the elements of one scalar without changing a shared page.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <param name="value">Element or sequence reference.</param>
    private void Set(int scalar, uint value)
    {
        var index = Page(scalar);
        var page = _pages[index];
        if (ReferenceEquals(page, _shared[index]))
        {
            var copy = new uint[PageLength];
            Array.Fill(copy, Unlisted);
            page?.CopyTo(copy, 0);
            page = copy;
            _pages[index] = page;
        }

        page![scalar % PageLength] = value;
    }

    /// <summary>Stores a sequence and points a scalar at it.</summary>
    /// <param name="scalar">Scalar value.</param>
    /// <param name="sequence">Expansion or contraction.</param>
    private void Set(int scalar, Sequence sequence)
    {
        Set(scalar, Reference + (uint)_sequences.Count);
        _sequences.Add(sequence);
    }

    /// <summary>Reads root mappings of single scalars.</summary>
    /// <param name="input">Table data.</param>
    private void ReadRuns(ref SequenceReader<byte> input)
    {
        const int kinds = 4;
        const int expansion = 1;
        const int ignorable = 3;
        var weights = ReadWeights(ref input);
        var scalar = 0;
        var rank = 0;
        for (var remaining = Read(ref input); remaining > 0; remaining--)
        {
            var header = Read(ref input);
            var kind = header % kinds;
            var count = kind == 0 ? 1 : Read(ref input);
            scalar += header / kinds;
            switch (kind)
            {
                case expansion:
                {
                    var elements = new uint[count];
                    foreach (ref var element in elements.AsSpan())
                    {
                        element = ReadElement(ref input, weights, ref rank);
                    }

                    Set(scalar, new Sequence(elements, null));
                    scalar++;
                    break;
                }

                case ignorable:
                {
                    Fill(ref scalar, count, 0, 0);
                    break;
                }

                default:
                {
                    Fill(ref scalar, count, ReadElement(ref input, weights, ref rank), PrimaryStep << PrimaryShift);
                    rank += count - 1;
                    break;
                }
            }
        }
    }

    /// <summary>Stores a run of single elements.</summary>
    /// <param name="scalar">First scalar, advanced past the run.</param>
    /// <param name="count">Scalars in the run.</param>
    /// <param name="element">First element.</param>
    /// <param name="step">Difference between neighbors.</param>
    private void Fill(ref int scalar, int count, uint element, uint step)
    {
        for (var index = 0; index < count; index++)
        {
            Set(scalar, element);
            element += step;
            scalar++;
        }
    }

    /// <summary>Reads explicit mappings of scalars and pairs.</summary>
    /// <param name="input">Table data.</param>
    /// <param name="count">Number of mappings.</param>
    private void ReadOverrides(ref SequenceReader<byte> input, int count)
    {
        for (var index = 0; index < count; index++)
        {
            var first = Read(ref input);
            var second = Read(ref input);
            var elements = new uint[Read(ref input)];
            for (var element = 0; element < elements.Length; element++)
            {
                elements[element] = (uint)Read(ref input);
            }

            if (second == 0)
            {
                Set(first, new Sequence(elements, null));
                continue;
            }

            // Shared contractions are copied, so a locale never changes the root table.
            var current = Find(first);
            var source = current < Reference ? new([current], null) : _sequences[(int)(current - Reference)];
            Dictionary<int, uint[]> pairs = source.Pairs is null ? [] : new(source.Pairs);
            pairs[second] = elements;
            Set(first, new Sequence(source.Elements, pairs));
        }
    }

    /// <summary>Elements of one scalar and of the pairs that it starts.</summary>
    /// <param name="Elements">Elements of the scalar alone.</param>
    /// <param name="Pairs">Elements by second scalar, or null.</param>
    private sealed record Sequence(uint[] Elements, Dictionary<int, uint[]>? Pairs)
    {
        /// <summary>Finds the longest match, which can skip marks that do not interact with the second scalar.</summary>
        /// <param name="text">Decomposed text.</param>
        /// <param name="index">Position after the first scalar.</param>
        /// <param name="consumed">Receives the position of a matched second scalar.</param>
        /// <returns>Matched elements.</returns>
        internal uint[] Match(string text, int index, ref int consumed)
        {
            if (Pairs is null)
            {
                return Elements;
            }

            var previous = -1;
            while (index < text.Length)
            {
                var rune = Rune.GetRuneAt(text, index);
                var order = UnicodeCanonicalData.Classes.GetValueOrDefault(rune.Value);
                if (order == 0 && previous > 0)
                {
                    break;
                }

                // A mark blocks later marks of the same combining class.
                if (order != previous && Pairs.TryGetValue(rune.Value, out var elements))
                {
                    consumed = index;
                    return elements;
                }

                if (order == 0)
                {
                    break;
                }

                previous = order;
                index += rune.Utf16SequenceLength;
            }

            return Elements;
        }
    }
}
