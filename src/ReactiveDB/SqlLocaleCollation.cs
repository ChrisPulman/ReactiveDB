// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Compares text by the pinned CLDR rules of one locale.</summary>
/// <remarks>Comparison, hashing and sort keys read the same weights, level by level, so they always agree.</remarks>
internal sealed class SqlLocaleCollation
{
    /// <summary>Elements kept on the stack before renting.</summary>
    private const int StackElements = 128;

    /// <summary>Level of the base letters.</summary>
    private const int Primary = 0;

    /// <summary>Level of the accents.</summary>
    private const int Secondary = 1;

    /// <summary>Level of case and other variants.</summary>
    private const int Tertiary = 2;

    /// <summary>Name of the lowest strength.</summary>
    private const string PrimaryName = "primary";

    /// <summary>Contract version of locale sort keys; the built-in policies use a different one.</summary>
    private const byte SortKeyVersion = 2;

    /// <summary>Supported locales, each followed by the regions whose standard rules are identical.</summary>
    private static readonly string[] Supported =
    [
        "root", "en us gb ca au ie nz za in", "de de at ch li lu be", "fr fr be ch lu mc", "it it ch sm va", "nl nl be", "pt pt br",
        "es es mx ar co cl pe us", "sv se fi", "da dk gl", "nb no", "fi fi", "pl pl", "cs cz", "tr tr cy",
    ];

    /// <summary>Canonical locales by accepted spelling.</summary>
    private static readonly FrozenDictionary<string, string> Locales = Spellings();

    /// <summary>Compared levels in order of significance.</summary>
    private readonly int[] _levels;

    /// <summary>Elements of the locale.</summary>
    private readonly SqlLocaleTable _table;

    /// <summary>Whether accents are compared.</summary>
    private readonly bool _accents;

    /// <summary>Initializes a new instance of the <see cref="SqlLocaleCollation"/> class.</summary>
    /// <param name="locale">Canonical locale name.</param>
    /// <param name="accents">Whether accents are compared.</param>
    /// <param name="cases">Whether case and other variants are compared.</param>
    private SqlLocaleCollation(string locale, bool accents, bool cases)
    {
        _table = SqlLocaleTable.Get(locale);
        _accents = accents;
        (_levels, var suffix, var strength) = (accents, cases) switch
        {
            (true, true) => ((int[])[Primary, Secondary, Tertiary], string.Empty, "tertiary"),
            (true, false) => ([Primary, Secondary], ".secondary", "secondary"),
            (false, true) => ([Primary, Tertiary], ".noaccent", PrimaryName),
            _ => ([Primary], ".primary", PrimaryName),
        };
        Name = $"{locale}{suffix}";
        var order = _table.UpperFirst ? "upper-first" : "lower-first";
        Description = $"locale={locale};strength={strength};normalization=nfd;case={(cases ? order : "ignored")}";
    }

    /// <summary>Gets the canonical spelling.</summary>
    internal string Name { get; }

    /// <summary>Gets the identity without the data version.</summary>
    internal string Description { get; }

    /// <summary>Binds a locale name with optional modifiers.</summary>
    /// <param name="parts">Lowercase name parts.</param>
    /// <returns>The policy, or null when the first part or a modifier is unsupported.</returns>
    internal static SqlLocaleCollation? Find(ReadOnlySpan<string> parts)
    {
        if (!Locales.TryGetValue(parts[0], out var locale))
        {
            return null;
        }

        var modifiers = parts[1..];
        var accents = true;
        var cases = true;
        foreach (var modifier in modifiers)
        {
            switch (modifier)
            {
                case PrimaryName or "secondary" or "tertiary" when modifiers.Length == 1:
                {
                    accents = modifier != PrimaryName;
                    cases = modifier == "tertiary";
                    break;
                }

                case "nocase" when cases:
                {
                    cases = false;
                    break;
                }

                case "noaccent" when accents:
                {
                    accents = false;
                    break;
                }

                default:
                    return null;
            }
        }

        return new(locale, accents, cases);
    }

    /// <summary>Compares two texts.</summary>
    /// <param name="x">First text.</param>
    /// <param name="y">Second text.</param>
    /// <returns>Relative order.</returns>
    internal int Compare(string x, string y)
    {
        if (string.Equals(x, y))
        {
            return 0;
        }

        var left = new SqlLocaleElements(stackalloc uint[StackElements]);
        var right = new SqlLocaleElements(stackalloc uint[StackElements]);
        try
        {
            _table.Append(x, ref left);
            _table.Append(y, ref right);
            return Compare(left.Items, right.Items);
        }
        finally
        {
            left.Release();
            right.Release();
        }
    }

    /// <summary>Hashes the compared weights.</summary>
    /// <param name="value">Text.</param>
    /// <returns>Hash code consistent with <see cref="Compare(string, string)"/>.</returns>
    internal int GetHashCode(string value)
    {
        var elements = new SqlLocaleElements(stackalloc uint[StackElements]);
        try
        {
            _table.Append(value, ref elements);
            HashCode hash = default;
            foreach (var level in _levels)
            {
                var index = 0;
                uint weight;
                do
                {
                    weight = Next(elements.Items, level, ref index);
                    hash.Add(weight);
                }
                while (weight != 0);
            }

            return hash.ToHashCode();
        }
        finally
        {
            elements.Release();
        }
    }

    /// <summary>Encodes the compared weights.</summary>
    /// <param name="value">Text.</param>
    /// <returns>Contract version byte, big-endian primary weights and one byte per weight of each further level, separated by zeros.</returns>
    internal byte[] SortKey(string value)
    {
        var elements = new SqlLocaleElements(stackalloc uint[StackElements]);
        try
        {
            _table.Append(value, ref elements);
            var items = elements.Items;

            // Each element adds at most one primary weight and one byte per further level, and each level ends with a terminator.
            var key = new byte[1 + ((items.Length + 1) * (_levels.Length + 1))];
            key[0] = SortKeyVersion;
            var length = 1;
            foreach (var level in _levels)
            {
                var index = 0;
                uint weight;
                do
                {
                    weight = Next(items, level, ref index);
                    if (level == Primary)
                    {
                        BinaryPrimitives.WriteUInt16BigEndian(key.AsSpan(length), (ushort)weight);
                        length += sizeof(ushort);
                    }
                    else
                    {
                        key[length] = (byte)weight;
                        length++;
                    }
                }
                while (weight != 0);
            }

            return key[..length];
        }
        finally
        {
            elements.Release();
        }
    }

    /// <summary>Lists accepted locale names.</summary>
    /// <returns>Canonical locales by spelling.</returns>
    private static FrozenDictionary<string, string> Spellings()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Supported)
        {
            var names = entry.Split(' ');
            result.Add(names[0], names[0]);
            for (var index = 1; index < names.Length; index++)
            {
                result.Add($"{names[0]}_{names[index]}", names[0]);
            }
        }

        return result.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Compares elements level by level.</summary>
    /// <param name="left">First elements.</param>
    /// <param name="right">Second elements.</param>
    /// <returns>Relative order.</returns>
    private int Compare(ReadOnlySpan<uint> left, ReadOnlySpan<uint> right)
    {
        foreach (var level in _levels)
        {
            var leftIndex = 0;
            var rightIndex = 0;
            uint first;
            do
            {
                first = Next(left, level, ref leftIndex);
                var second = Next(right, level, ref rightIndex);
                if (first != second)
                {
                    return first.CompareTo(second);
                }
            }
            while (first != 0);
        }

        return 0;
    }

    /// <summary>Reads the next weight of a level.</summary>
    /// <param name="elements">Collation elements.</param>
    /// <param name="level">Comparison level.</param>
    /// <param name="index">Current position, advanced past the weight.</param>
    /// <returns>Nonzero weight, or zero at the end.</returns>
    private uint Next(ReadOnlySpan<uint> elements, int level, ref int index)
    {
        while (index < elements.Length)
        {
            var element = elements[index];
            index++;
            var weight = level switch
            {
                Primary => element >> SqlLocaleTable.PrimaryShift,
                Secondary => (byte)(element >> SqlLocaleTable.SecondaryShift),
                _ => Variant(element),
            };
            if (weight != 0)
            {
                return weight;
            }
        }

        return 0;
    }

    /// <summary>Reads a tertiary weight in the case order of the locale.</summary>
    /// <param name="element">Packed element.</param>
    /// <returns>Weight, or zero when the element does not take part.</returns>
    private uint Variant(uint element)
    {
        const uint caseBits = 0xC0;
        const uint variantBits = 0x3F;
        uint weight = (byte)element;
        if (weight == 0 || (!_accents && element >> SqlLocaleTable.PrimaryShift == 0))
        {
            return 0;
        }

        return _table.UpperFirst ? weight ^ caseBits : weight & variantBits;
    }
}
