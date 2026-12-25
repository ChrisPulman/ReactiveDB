// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Makes the values of one column.</summary>
internal sealed class SampleGenerator
{
    /// <summary>Rows between two attempts to find a value that is not used.</summary>
    private const long AttemptStep = 1L << 40;

    /// <summary>Characters that every email address fits into.</summary>
    private const int LongestEmail = 50;

    /// <summary>All parts of a share.</summary>
    private const int Percent = 100;

    /// <summary>Column number that everything about one person shares.</summary>
    private const int PersonColumn = -1;

    /// <summary>Number before the first reference, whose columns share their choice.</summary>
    private const int ReferenceColumns = -2;

    /// <summary>The filled column.</summary>
    private readonly SampleColumn _column;

    /// <summary>How values are made.</summary>
    private readonly SampleRule _rule;

    /// <summary>Numbers of this column.</summary>
    private readonly SampleMixer _own;

    /// <summary>Numbers that name, email and place of one row share.</summary>
    private readonly SampleMixer _person;

    /// <summary>Makes a value from the row number and the number for the choice.</summary>
    private readonly Func<long, long, object?> _make;

    /// <summary>Initializes a new instance of the <see cref="SampleGenerator"/> class.</summary>
    /// <param name="column">Column.</param>
    /// <param name="rule">Rule.</param>
    /// <param name="selection">Selection of values.</param>
    /// <param name="position">Position of the column in the table.</param>
    /// <exception cref="InputException">The setting of the rule is wrong.</exception>
    internal SampleGenerator(SampleColumn column, SampleRule rule, int selection, int position)
    {
        (_column, _rule) = (column, rule);
        _own = new(selection, column.Reference is null || rule.Kind is not SampleKind.Reference ? position : ReferenceColumns - column.ReferenceNumber);
        _person = new(selection, PersonColumn);
        _make = Create();
    }

    /// <summary>Gets a value indicating whether every value differs from all others.</summary>
    internal bool IsDistinct => _rule.Kind switch
    {
        SampleKind.Sequence or SampleKind.Identifier => true,
        SampleKind.Email => _column.Shape.Size >= LongestEmail,
        SampleKind.Reference => _column.IsUnique,
        _ => _column.IsUnique && IsText(_rule.Kind),
    };

    /// <summary>Gets a value indicating whether the values refer to rows of another table.</summary>
    internal bool IsReference => _rule.Kind is SampleKind.Reference;

    /// <summary>Makes a value.</summary>
    /// <param name="row">Row number from zero.</param>
    /// <param name="attempt">Number of earlier values that were in use.</param>
    /// <returns>The value with the type of the column, or null.</returns>
    internal object? Value(long row, int attempt)
    {
        const int sharePart = 9;
        var choice = row + (attempt * AttemptStep);
        if (_own.Pick(choice, Percent, sharePart) < _rule.EmptyShare || _make(row, choice) is not { } value)
        {
            return null;
        }

        if (_rule.Kind is SampleKind.Reference && _column.Shape.Family is TypeFamily.Other)
        {
            return value;
        }

        return SampleValue.Fit(_column.Column.Name, _column.Shape, value is string text ? Shorten(row, text) : value);
    }

    /// <summary>Reports whether a rule makes texts that can appear twice.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <returns>Whether unique columns need a number after the text.</returns>
    private static bool IsText(SampleKind kind) =>
        kind is SampleKind.FirstName or SampleKind.LastName or SampleKind.FullName or SampleKind.Company or SampleKind.City
            or SampleKind.Country or SampleKind.Street or SampleKind.Phone or SampleKind.Words;

    /// <summary>Selects a word.</summary>
    /// <param name="mixer">Numbers.</param>
    /// <param name="words">Words.</param>
    /// <param name="choice">Number for the choice.</param>
    /// <param name="part">Number of the word in the row.</param>
    /// <returns>The word.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Pick(SampleMixer mixer, IReadOnlyList<string> words, long choice, int part = 0) => words[(int)mixer.Pick(choice, words.Count, part)];

    /// <summary>Prepares the values.</summary>
    /// <returns>A function that makes a value.</returns>
    /// <exception cref="InputException">The setting of the rule is wrong.</exception>
    private Func<long, long, object?> Create()
    {
        var name = _column.Column.Name;
        switch (_rule.Kind)
        {
            case SampleKind.Sequence:
            {
                var first = SampleRange.First(name, _rule.Setting);
                return (row, _) => (decimal)first + row;
            }

            case SampleKind.Number:
                return CreateNumber(SampleRange.Numbers(name, _rule.Setting));
            case SampleKind.Date:
                return CreateDate(SampleRange.Dates(name, _rule.Setting));
            case SampleKind.Choice:
            {
                var choices = SampleRange.Choices(name, _rule.Setting);
                return (_, choice) => Pick(_own, choices, choice);
            }

            case SampleKind.Reference:
                return CreateReference(name);
            default:
                return CreateText();
        }
    }

    /// <summary>Prepares references to existing rows.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>A function that selects a key. A unique column gets every key once.</returns>
    /// <exception cref="InputException">There is no row to refer to.</exception>
    private Func<long, long, object?> CreateReference(string name)
    {
        var (parents, part) = (_column.Parents, _column.ReferencePart);
        if (parents.Count == 0)
        {
            throw new InputException($"{name}: {_column.ReferenceName} has no {(_column.IsUnique ? "unused rows" : "rows")}. Fill that table first.");
        }

        if (!_column.IsUnique)
        {
            return (_, choice) => parents[(int)_own.Pick(choice, parents.Count)][part];
        }

        var (first, step) = _own.Walk(parents.Count);
        return (row, _) => parents[(int)((first + (row % parents.Count * step)) % parents.Count)][part];
    }

    /// <summary>Prepares numbers of a range.</summary>
    /// <param name="range">Smallest and largest number.</param>
    /// <returns>A function that makes a number.</returns>
    private Func<long, long, object?> CreateNumber((decimal First, decimal Last) range)
    {
        const int fractionDigits = 6;
        var count = Math.Min(decimal.Floor(range.Last - range.First) + 1, long.MaxValue);
        return _column.Shape.Family is TypeFamily.Integer
            ? (_, choice) => range.First + _own.Pick(choice, (long)count)
            : (_, choice) => range.First + (decimal.Round((decimal)_own.Fraction(choice), fractionDigits) * (range.Last - range.First));
    }

    /// <summary>Prepares dates of a range.</summary>
    /// <param name="range">First and last day.</param>
    /// <returns>A function that makes a date, with a time when the column has one.</returns>
    private Func<long, long, object?> CreateDate((DateOnly First, DateOnly Last) range)
    {
        const int daySeconds = 24 * 60 * 60;
        var (first, days) = (range.First.ToDateTime(TimeOnly.MinValue), range.Last.DayNumber - range.First.DayNumber + 1);
        var hasTime = _column.Shape.Family is TypeFamily.Timestamp or TypeFamily.Instant;
        return (_, choice) => first.AddDays(_own.Pick(choice, days)).AddSeconds(hasTime ? _own.Pick(choice, daySeconds, 1) : 0);
    }

    /// <summary>Prepares names, places and other values without a setting.</summary>
    /// <returns>A function that makes a value.</returns>
    private Func<long, long, object?> CreateText()
    {
        const int daySeconds = 24 * 60 * 60;
        const int largestHouse = 180;
        const int phoneNumbers = 10_000_000;
        const int answers = 2;
        return _rule.Kind switch
        {
            SampleKind.FirstName => (_, choice) => Pick(_person, SampleWords.First, choice),
            SampleKind.LastName => (_, choice) => Pick(_person, SampleWords.Last, choice, 1),
            SampleKind.FullName => (_, choice) => $"{Pick(_person, SampleWords.First, choice)} {Pick(_person, SampleWords.Last, choice, 1)}",
            SampleKind.Email => (row, choice) =>
                $"{Pick(_person, SampleWords.First, choice).ToLowerInvariant()}.{Pick(_person, SampleWords.Last, choice, 1).ToLowerInvariant()}{_column.Next + row}@example.com",
            SampleKind.Company => (_, choice) => $"{Pick(_own, SampleWords.Last, choice)} {Pick(_own, SampleWords.Companies, choice, 1)}",
            SampleKind.City => (_, choice) => Place(choice).City,
            SampleKind.Country => (_, choice) => Place(choice).Country,
            SampleKind.Street => (_, choice) => $"{_own.Pick(choice, largestHouse, 1) + 1} {Pick(_own, SampleWords.Streets, choice)}",
            SampleKind.Phone => (_, choice) => $"+1 555 {_own.Pick(choice, phoneNumbers):000 0000}",
            SampleKind.Words => (_, choice) => Phrase(choice),
            SampleKind.Time => (_, choice) => DateTime.UnixEpoch.AddSeconds(_own.Pick(choice, daySeconds)),
            SampleKind.Boolean => (_, choice) => _own.Pick(choice, answers) != 0,
            SampleKind.Identifier => (_, choice) => Identifier(choice),
            _ => static (_, _) => null,
        };
    }

    /// <summary>Selects a city.</summary>
    /// <param name="choice">Number for the choice.</param>
    /// <returns>The city and its country.</returns>
    private (string City, string Country) Place(long choice)
    {
        const int placePart = 2;
        return SampleWords.Places[(int)_person.Pick(choice, SampleWords.Places.Count, placePart)];
    }

    /// <summary>Writes a few words.</summary>
    /// <param name="choice">Number for the choice.</param>
    /// <returns>Two or three words with a capital letter at the start.</returns>
    private string Phrase(long choice)
    {
        const int lengthPart = 3;
        const int lengths = 2;
        const int lastPart = 2;
        var first = Pick(_own, SampleWords.Words, choice);
        var text = $"{char.ToUpperInvariant(first[0])}{first[1..]} {Pick(_own, SampleWords.Words, choice, 1)}";
        return _own.Pick(choice, lengths, lengthPart) == 0 ? text : $"{text} {Pick(_own, SampleWords.Words, choice, lastPart)}";
    }

    /// <summary>Makes an identifier with the marks of a random one.</summary>
    /// <param name="choice">Number for the choice.</param>
    /// <returns>The identifier.</returns>
    private Guid Identifier(long choice)
    {
        Span<byte> bytes = stackalloc byte[16];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(bytes, _own.Next(choice));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64BigEndian(bytes[sizeof(ulong)..], _own.Next(choice, 1));
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new(bytes, true);
    }

    /// <summary>Adds a number to texts that must differ, and shortens texts to the length of the column.</summary>
    /// <param name="row">Row number.</param>
    /// <param name="text">Text.</param>
    /// <returns>A text that fits.</returns>
    private string Shorten(long row, string text)
    {
        var length = _column.Shape.Family is TypeFamily.Text ? Math.Max(_column.Shape.Size, 1) : int.MaxValue;
        var number = _column.IsUnique && IsText(_rule.Kind) ? $" {_column.Next + row}" : string.Empty;
        return text.Length + number.Length <= length ? text + number : $"{text[..Math.Max(length - number.Length, 0)]}{number}".Trim();
    }
}
