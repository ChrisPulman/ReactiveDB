// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>Compiles a regular expression into steps that run in one pass over a text.</summary>
/// <param name="pattern">Regular expression.</param>
/// <param name="ignoreCase">Whether capital and small letters are equal.</param>
internal sealed class PatternParser(string pattern, bool ignoreCase)
{
    /// <summary>Largest count of a repetition.</summary>
    private const int MaximumCount = 1_000;

    /// <summary>Largest number of steps.</summary>
    private const int MaximumSteps = 20_000;

    /// <summary>Digits of a character number after \x.</summary>
    private const int ShortCode = 2;

    /// <summary>Digits of a character number after \u.</summary>
    private const int LongCode = 4;

    /// <summary>Next unread character.</summary>
    private int _position;

    /// <summary>Gets the number of groups.</summary>
    internal int Groups { get; private set; }

    /// <summary>Compiles the whole expression.</summary>
    /// <returns>Steps that end with a match.</returns>
    /// <exception cref="FormatException">The expression is not complete or not supported.</exception>
    internal PatternStep[] Parse()
    {
        var steps = Alternatives();
        if (_position < pattern.Length)
        {
            throw new FormatException("A closing parenthesis has no opening one.");
        }

        return [.. steps, new(PatternOperation.Match)];
    }

    /// <summary>Repeats a part.</summary>
    /// <param name="part">Steps of the part.</param>
    /// <param name="minimum">Smallest count.</param>
    /// <param name="maximum">Largest count, or a negative number for any count.</param>
    /// <param name="isLazy">Whether fewer repetitions are preferred.</param>
    /// <returns>The steps.</returns>
    /// <exception cref="FormatException">The result is too long.</exception>
    private static List<PatternStep> Repeat(List<PatternStep> part, int minimum, int maximum, bool isLazy)
    {
        var copies = Math.Max(minimum, maximum) + 1L;
        if (copies * part.Count > MaximumSteps)
        {
            throw new FormatException("The regular expression repeats too much.");
        }

        var steps = new List<PatternStep>();
        for (var count = 0; count < minimum; count++)
        {
            steps.AddRange(part);
        }

        if (maximum < 0)
        {
            steps.Add(Split(1, part.Count + 1 + 1, isLazy));
            steps.AddRange(part);
            steps.Add(new(PatternOperation.Jump, -part.Count - 1));
            return steps;
        }

        for (var count = maximum - minimum; count > 0; count--)
        {
            steps.Add(Split(1, count * (part.Count + 1), isLazy));
            steps.AddRange(part);
        }

        return steps;
    }

    /// <summary>Reads a count.</summary>
    /// <param name="text">Digits.</param>
    /// <returns>The number, or null for other text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int? Count(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Reads the counts between braces.</summary>
    /// <param name="text">One count, or two with a comma. The second one can be missing.</param>
    /// <returns>The counts, or null for other text.</returns>
    private static (int Minimum, int Maximum)? ReadCounts(string text)
    {
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            return Count(text) is { } exact ? (exact, exact) : null;
        }

        var last = comma == text.Length - 1 ? -1 : Count(text[(comma + 1)..]);
        return Count(text[..comma]) is { } minimum && last is { } maximum ? (minimum, maximum) : null;
    }

    /// <summary>Creates a step that continues inside or behind a part.</summary>
    /// <param name="inside">Distance to the part.</param>
    /// <param name="behind">Distance to the step after it.</param>
    /// <param name="isLazy">Whether to prefer the step after it.</param>
    /// <returns>The step.</returns>
    private static PatternStep Split(int inside, int behind, bool isLazy) =>
        isLazy ? new(PatternOperation.Split, behind, inside) : new(PatternOperation.Split, inside, behind);

    /// <summary>Compiles parts separated by vertical bars.</summary>
    /// <returns>The steps.</returns>
    private List<PatternStep> Alternatives()
    {
        var steps = Sequence();
        while (Take('|'))
        {
            var other = Sequence();
            steps = [new(PatternOperation.Split, 1, steps.Count + 1 + 1), .. steps, new(PatternOperation.Jump, other.Count + 1), .. other];
        }

        return steps;
    }

    /// <summary>Compiles parts that follow each other.</summary>
    /// <returns>The steps.</returns>
    /// <exception cref="FormatException">The result is too long.</exception>
    private List<PatternStep> Sequence()
    {
        var steps = new List<PatternStep>();
        while (_position < pattern.Length && pattern[_position] is not ('|' or ')'))
        {
            steps.AddRange(Quantified(Atom()));
            if (steps.Count > MaximumSteps)
            {
                throw new FormatException("The regular expression is too long.");
            }
        }

        return steps;
    }

    /// <summary>Applies the counts behind a part.</summary>
    /// <param name="part">Steps of the part.</param>
    /// <returns>The steps.</returns>
    private List<PatternStep> Quantified(List<PatternStep> part)
    {
        while (_position < pattern.Length)
        {
            var counts = pattern[_position] switch
            {
                '*' => ((int Minimum, int Maximum)?)(0, -1),
                '+' => (1, -1),
                '?' => (0, 1),
                '{' => Counts(),
                _ => null,
            };
            if (counts is not var (minimum, maximum))
            {
                break;
            }

            _position++;
            part = Repeat(part, minimum, maximum, Take('?'));
        }

        return part;
    }

    /// <summary>Reads counts in braces and moves to the closing one.</summary>
    /// <returns>The smallest and largest count, or null when the brace is an ordinary character.</returns>
    /// <exception cref="FormatException">A count is too large or the order is wrong.</exception>
    private (int Minimum, int Maximum)? Counts()
    {
        var end = pattern.IndexOf('}', _position);
        if (end < 0 || ReadCounts(pattern[(_position + 1)..end]) is not var (minimum, maximum))
        {
            return null;
        }

        _position = end;
        return Math.Max(minimum, maximum) <= MaximumCount && (maximum < 0 || maximum >= minimum)
            ? (minimum, maximum)
            : throw new FormatException("Counts in braces go from 0 to 1,000 and the smaller one comes first.");
    }

    /// <summary>Compiles one character, set, group or condition.</summary>
    /// <returns>The steps.</returns>
    /// <exception cref="FormatException">A count has nothing to repeat.</exception>
    private List<PatternStep> Atom()
    {
        var character = pattern[_position];
        _position++;
        return character switch
        {
            '(' => Group(),
            '[' => [new(PatternOperation.Read, Set: Set())],
            '.' => [new(PatternOperation.Read, Set: Other('\n'))],
            '^' => [new(PatternOperation.LineStart)],
            '$' => [new(PatternOperation.LineEnd)],
            '\\' => [Escape()],
            '*' or '+' or '?' => throw new FormatException($"'{character}' has nothing to repeat."),
            _ => [new(PatternOperation.Read, Set: One(character))],
        };
    }

    /// <summary>Compiles a group after its opening parenthesis.</summary>
    /// <returns>The steps.</returns>
    /// <exception cref="FormatException">The group is not closed or has an unknown option.</exception>
    private List<PatternStep> Group()
    {
        var isCounted = !Take('?');
        if (!isCounted && !Take(':'))
        {
            throw new FormatException("Only groups that start with '(' or '(?:' are supported.");
        }

        Groups += isCounted ? 1 : 0;
        var number = Groups;
        var steps = Alternatives();
        if (!Take(')'))
        {
            throw new FormatException("A parenthesis is not closed.");
        }

        return isCounted ? [new(PatternOperation.Save, number + number), .. steps, new(PatternOperation.Save, number + number + 1)] : steps;
    }

    /// <summary>Compiles an escape after its backslash.</summary>
    /// <returns>The step.</returns>
    /// <exception cref="FormatException">The escape refers to a group or is not complete.</exception>
    private PatternStep Escape()
    {
        var character = _position < pattern.Length ? pattern[_position] : throw new FormatException("A backslash needs a character after it.");
        if (character is 'b' or 'B')
        {
            _position++;
            return new(character is 'b' ? PatternOperation.Boundary : PatternOperation.NoBoundary);
        }

        if (character is >= '1' and <= '9')
        {
            throw new FormatException("A pattern cannot refer to its own groups. Use $1 in the replacement.");
        }

        var set = new PatternSet(ignoreCase);
        _ = AddEscape(set);
        return new(PatternOperation.Read, Set: set);
    }

    /// <summary>Adds the characters of an escape to a set.</summary>
    /// <param name="set">Destination.</param>
    /// <returns>The character, or null for a kind of characters.</returns>
    private char? AddEscape(PatternSet set)
    {
        var character = pattern[_position];
        _position++;
        if (character is 'd' or 'D' or 'w' or 'W' or 's' or 'S')
        {
            set.Add(character);
            return null;
        }

        var value = character switch
        {
            'n' => '\n',
            'r' => '\r',
            't' => '\t',
            'x' => Code(ShortCode),
            'u' => Code(LongCode),
            _ => character,
        };
        set.Add(value, value);
        return value;
    }

    /// <summary>Reads a character number.</summary>
    /// <param name="length">Number of digits.</param>
    /// <returns>The character.</returns>
    /// <exception cref="FormatException">The digits are missing.</exception>
    private char Code(int length)
    {
        var end = _position + length;
        if (end > pattern.Length || !int.TryParse(pattern.AsSpan(_position, length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            throw new FormatException($"Write {length} hexadecimal digits for the number of a character.");
        }

        _position = end;
        return (char)value;
    }

    /// <summary>Compiles a set after its opening bracket.</summary>
    /// <returns>The set.</returns>
    /// <exception cref="FormatException">The set is not closed or a range is reversed.</exception>
    private PatternSet Set()
    {
        var set = new PatternSet(ignoreCase) { IsNegated = Take('^') };
        var isFirst = true;
        while (_position < pattern.Length && (isFirst || pattern[_position] is not ']'))
        {
            isFirst = false;
            if (SetCharacter(set) is not { } first || !StartsRange())
            {
                continue;
            }

            _position++;
            set.Add(first, SetCharacter(set) is { } last && last >= first ? last : throw new FormatException("A range in brackets starts with the smaller character."));
        }

        return Take(']') ? set : throw new FormatException("A bracket is not closed.");
    }

    /// <summary>Reports whether a hyphen with an end follows.</summary>
    /// <returns>Whether the characters before and after it form a range.</returns>
    private bool StartsRange() => _position + 1 < pattern.Length && pattern[_position] is '-' && pattern[_position + 1] is not ']';

    /// <summary>Adds the next character of a set.</summary>
    /// <param name="set">Destination.</param>
    /// <returns>The character, or null for a kind of characters.</returns>
    private char? SetCharacter(PatternSet set)
    {
        var character = pattern[_position];
        _position++;
        if (character is '\\' && _position < pattern.Length)
        {
            return AddEscape(set);
        }

        set.Add(character, character);
        return character;
    }

    /// <summary>Creates a set with one character.</summary>
    /// <param name="character">Character.</param>
    /// <returns>The set.</returns>
    private PatternSet One(char character)
    {
        var set = new PatternSet(ignoreCase);
        set.Add(character, character);
        return set;
    }

    /// <summary>Creates a set with every character except one.</summary>
    /// <param name="character">Character.</param>
    /// <returns>The set.</returns>
    private PatternSet Other(char character)
    {
        var set = One(character);
        set.IsNegated = true;
        return set;
    }

    /// <summary>Reads an expected character.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether it was next.</returns>
    private bool Take(char character)
    {
        if (_position >= pattern.Length || pattern[_position] != character)
        {
            return false;
        }

        _position++;
        return true;
    }
}
