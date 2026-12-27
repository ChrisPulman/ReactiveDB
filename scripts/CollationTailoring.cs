// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB.Generation;

/// <summary>Applies the standard CLDR tailoring rules of one locale to the packed root weights.</summary>
/// <param name="root">Root mappings of single scalars.</param>
/// <param name="pairs">Root mappings of scalar pairs.</param>
/// <remarks>
/// Supports the rule syntax of the bundled locales: resets, <c>[before 1]</c>, the three relation strengths, expansions, comments,
/// escapes and <c>[caseFirst upper]</c>. Any other setting, or a weight without room, stops generation instead of being approximated.
/// </remarks>
internal sealed partial class CollationTailoring(SortedDictionary<int, uint[]> root, Dictionary<(int First, int Second), uint[]> pairs)
{
    /// <summary>Case bits of a string that mixes capital and small letters.</summary>
    private const uint MixedCase = 1;

    /// <summary>Six-bit tertiary weight without the case bits.</summary>
    private const uint TertiaryMask = 0x3F;

    /// <summary>Elements of the current position; the last one is tailored by the next relation.</summary>
    private readonly List<uint> _position = [];

    /// <summary>Packed elements that a relation already uses.</summary>
    private readonly HashSet<uint> _assigned = [];

    /// <summary>Whether the current weights are used only by tailored strings.</summary>
    private bool _isolated;

    /// <summary>Gets the tailored mappings; the second scalar is zero for a single scalar.</summary>
    internal SortedDictionary<(int First, int Second), uint[]> Overrides { get; } = [];

    /// <summary>Gets a value indicating whether capital letters sort before small letters.</summary>
    internal bool UpperFirst { get; private set; }

    /// <summary>Reads the standard rules of a CLDR file; a file without them uses the root order.</summary>
    /// <param name="xml">CLDR collation file.</param>
    /// <exception cref="FormatException">The rules use unsupported syntax.</exception>
    internal void Apply(string xml)
    {
        var rules = Rules().Match(xml).Groups["rules"].Value;
        var consumed = 0;
        for (var token = Tokens().Match(rules); token.Success; token = token.NextMatch())
        {
            if (token.Index != consumed)
            {
                throw new FormatException($"Unsupported collation rule at: {rules[consumed..]}");
            }

            consumed += token.Length;
            UpperFirst |= token.Groups["upper"].Success;
            if (token.Groups["reset"].Success)
            {
                Reset(Text(token.Groups["reset"].Value), token.Groups["before"].Success);
                continue;
            }

            if (!token.Groups["relation"].Success)
            {
                continue;
            }

            Relate(token.Groups["relation"].Length, Text(token.Groups["text"].Value), Text(token.Groups["extension"].Value));
        }

        if (consumed != rules.Length)
        {
            throw new FormatException($"Unsupported collation rule at: {rules[consumed..]}");
        }
    }

    /// <summary>Finds the rules of the standard collation.</summary>
    /// <returns>Expression.</returns>
    [GeneratedRegex("""<collation type="standard"[^>]*>\s*(?:<!--(?:(?!-->).)*-->\s*)*<cr><!\[CDATA\[(?<rules>.*?)\]\]>""", RegexOptions.Singleline)]
    private static partial Regex Rules();

    /// <summary>Splits rules into settings, resets and relations.</summary>
    /// <returns>Expression.</returns>
    [GeneratedRegex("""\s+|\#[^\n]*|(?<upper>\[caseFirst\ upper\])|&(?<before>\[before\ 1\])?(?<reset>[^\s<&\#\[]+)|(?<relation><{1,3})(?<text>[^\s<&/\#\[]+)(?:/(?<extension>[^\s<&\#\[]+))?""")]
    private static partial Regex Tokens();

    /// <summary>Decodes escapes and normalizes a rule string.</summary>
    /// <param name="text">Rule text.</param>
    /// <returns>Canonically decomposed scalars.</returns>
    private static int[] Text(string text)
    {
        var decoded = Escapes().Replace(text, static match => ((char)int.Parse(match.Groups[1].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)).ToString());
        var result = new List<int>();
        foreach (var rune in UnicodeCanonical.Decompose(decoded).EnumerateRunes())
        {
            result.Add(rune.Value);
        }

        return [.. result];
    }

    /// <summary>Finds escaped UTF-16 code units.</summary>
    /// <returns>Expression.</returns>
    [GeneratedRegex(@"\\u([0-9A-Fa-f]{4})")]
    private static partial Regex Escapes();

    /// <summary>Selects the next free primary weight.</summary>
    /// <param name="last">Current element.</param>
    /// <returns>Next element.</returns>
    private static uint NextLetter(uint last)
    {
        var primary = last >> CollationCompiler.PrimaryShift;
        Require(primary != 0 && (primary + 1) % CollationCompiler.PrimaryStep != 0);
        return Pack(primary + 1, CollationCompiler.CommonSecondary, CollationCompiler.CommonTertiary);
    }

    /// <summary>Selects the next free secondary weight.</summary>
    /// <param name="last">Current element.</param>
    /// <returns>Next element.</returns>
    private static uint NextVariant(uint last)
    {
        var primary = last >> CollationCompiler.PrimaryShift;
        var secondary = ((last >> CollationCompiler.SecondaryShift) & byte.MaxValue) + 1;
        Require(primary == 0 ? secondary % CollationCompiler.AccentStep != 0 : secondary < CollationCompiler.FirstVariant);
        return Pack(primary, secondary, CollationCompiler.CommonTertiary);
    }

    /// <summary>Selects the case of one tailored letter from the string's root letters.</summary>
    /// <param name="cases">Case of each root letter.</param>
    /// <param name="letter">Tailored letter position.</param>
    /// <param name="count">Number of tailored letters.</param>
    /// <returns>Case bits; the last letter combines all remaining root letters.</returns>
    private static uint Case(List<uint> cases, int letter, int count)
    {
        if (letter >= cases.Count)
        {
            return 0;
        }

        var result = cases[letter];
        return letter == count - 1 && cases.FindIndex(letter, item => item != result) >= 0 ? MixedCase : result;
    }

    /// <summary>Counts elements with a primary weight.</summary>
    /// <param name="elements">Packed elements.</param>
    /// <returns>Count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Letters(List<uint> elements) => elements.FindAll(static element => element >> CollationCompiler.PrimaryShift != 0).Count;

    /// <summary>Combines weights without case bits.</summary>
    /// <param name="primary">Primary weight.</param>
    /// <param name="secondary">Secondary weight.</param>
    /// <param name="tertiary">Tertiary weight.</param>
    /// <returns>Packed element.</returns>
    private static uint Pack(uint primary, uint secondary, uint tertiary) =>
        (primary << CollationCompiler.PrimaryShift) | (secondary << CollationCompiler.SecondaryShift) | tertiary;

    /// <summary>Stops when a rule cannot be represented exactly.</summary>
    /// <param name="condition">Required condition.</param>
    /// <exception cref="FormatException">The condition is false.</exception>
    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new FormatException("The tailoring has no exact weight in the packed table.");
        }
    }

    /// <summary>Moves to the elements of a string.</summary>
    /// <param name="text">Anchor.</param>
    /// <param name="before">Whether to continue just before its primary weight.</param>
    private void Reset(int[] text, bool before)
    {
        _position.Clear();
        _position.AddRange(Elements(text, true));
        _isolated = false;
        if (!before)
        {
            return;
        }

        var primary = (_position[^1] >> CollationCompiler.PrimaryShift) - CollationCompiler.PrimaryStep;
        _position[^1] = Pack(primary, CollationCompiler.CommonSecondary, CollationCompiler.CommonTertiary);
    }

    /// <summary>Assigns the next weight after the current position to a string.</summary>
    /// <param name="strength">Relation strength from 1 to 3.</param>
    /// <param name="text">Tailored scalars.</param>
    /// <param name="extension">Scalars whose elements follow the tailored ones.</param>
    private void Relate(int strength, int[] text, int[] extension)
    {
        const int accentRelation = 2;
        var (cases, upper) = Cases(text);
        _position[^1] = strength switch
        {
            1 => NextLetter(_position[^1]),
            accentRelation => NextVariant(_position[^1]),
            _ => NextTertiary(_position[^1], upper),
        };

        _isolated |= strength <= accentRelation;

        // Accent weights are tailored per letter, so different letters may share one.
        Require(_position[^1] >> CollationCompiler.PrimaryShift == 0 || _assigned.Add(_position[^1]));
        Require(text.Length is 1 or CollationCompiler.PairLength);
        foreach (var (first, _) in pairs.Keys)
        {
            // The runtime table replaces the whole mapping of a single scalar, including its root contractions.
            Require(text.Length != 1 || first != text[0]);
        }

        Overrides[(text[0], text.Length == 1 ? 0 : text[1])] = [.. Cased(cases, upper), .. Elements(extension, false)];
    }

    /// <summary>Adds the case of the tailored string to the current position.</summary>
    /// <param name="cases">Case of each root letter.</param>
    /// <param name="upper">Whether every letter is a capital.</param>
    /// <returns>Packed elements.</returns>
    private uint[] Cased(List<uint> cases, bool upper)
    {
        var letters = Letters(_position);
        var elements = new uint[_position.Count];
        var letter = 0;
        for (var index = 0; index < elements.Length; index++)
        {
            var element = _position[index];
            elements[index] = element;
            if (element >> CollationCompiler.PrimaryShift == 0)
            {
                continue;
            }

            if (_isolated && index < elements.Length - 1)
            {
                element = (element & ~TertiaryMask) | (upper ? CollationCompiler.UpperTertiary : CollationCompiler.CommonTertiary);
            }

            elements[index] = element | (Case(cases, letter, letters) << CollationCompiler.CaseShift);
            letter++;
        }

        return elements;
    }

    /// <summary>Selects the next weight that no root string uses, at the third level.</summary>
    /// <param name="last">Current element.</param>
    /// <param name="upper">Whether the string is all capitals.</param>
    /// <returns>Next element.</returns>
    private uint NextTertiary(uint last, bool upper)
    {
        // Tailored letters keep the ordinary capital weight where it fits, so that ignoring accents still pairs them with their base letter.
        var next = (last & TertiaryMask) + 1;
        next = _isolated && upper ? Math.Max(next, CollationCompiler.UpperTertiary) : next;
        Require(next <= TertiaryMask && (_isolated || next % CollationCompiler.TertiaryStep != 0));
        return (last & ~(uint)byte.MaxValue) | next;
    }

    /// <summary>Reads the case of each root letter in a string.</summary>
    /// <param name="text">Tailored scalars.</param>
    /// <returns>Case bits and whether every letter is a capital.</returns>
    private (List<uint> Cases, bool Upper) Cases(int[] text)
    {
        var cases = new List<uint>();
        foreach (var scalar in text)
        {
            foreach (var element in root[scalar])
            {
                if (element >> CollationCompiler.PrimaryShift != 0)
                {
                    cases.Add((element & byte.MaxValue) >> CollationCompiler.CaseShift);
                }
            }
        }

        return (cases, cases.TrueForAll(static item => item == CollationCompiler.UpperCase));
    }

    /// <summary>Looks up a string with the tailoring applied so far.</summary>
    /// <param name="text">Decomposed scalars.</param>
    /// <param name="plain">Whether to clear the case bits.</param>
    /// <returns>Packed elements.</returns>
    private List<uint> Elements(int[] text, bool plain)
    {
        var result = new List<uint>();
        for (var index = 0; index < text.Length; index++)
        {
            var second = index + 1 < text.Length ? text[index + 1] : 0;
            if (second != 0 && (Overrides.TryGetValue((text[index], second), out var elements) || pairs.TryGetValue((text[index], second), out elements)))
            {
                index++;
            }
            else if (!Overrides.TryGetValue((text[index], 0), out elements))
            {
                elements = root[text[index]];
            }

            result.AddRange(elements);
        }

        return plain ? result.ConvertAll(static element => element & ~(uint)byte.MaxValue | (element & TertiaryMask)) : result;
    }
}
