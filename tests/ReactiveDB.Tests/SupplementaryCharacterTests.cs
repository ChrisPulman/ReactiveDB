// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks regular expressions with characters outside the basic plane.</summary>
public sealed class SupplementaryCharacterTests
{
    /// <summary>Classes, quantifiers, replacements and splits use whole characters.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("regexp_extract('a😀b', 'a.b')", "a😀b")]
    [Arguments("regexp_matches('😀', '^.$') AS a, regexp_matches('😀', '^..$') AS b", "True,False")]
    [Arguments("regexp_replace('😀😁', '[😀]', 'x')", "x😁")]
    [Arguments("regexp_replace('a😀b', '.', 'x', 'g')", "xxx")]
    [Arguments("regexp_extract_all('😀a😁', '[^a]')", "[😀 😁]")]
    [Arguments("regexp_extract('😀😀😀', '😀{2}')", "😀😀")]
    [Arguments("regexp_extract('😀😀', '😀+')", "😀😀")]
    [Arguments("regexp_matches('😁', '[😀-😂]') AS a, regexp_matches('😃', '[😀-😂]') AS b", "True,False")]
    [Arguments("regexp_split_to_array('a😀b😀c', '😀')", "[a b c]")]
    [Arguments("""regexp_extract('x𝟘𝟙y', '\d+')""", "𝟘𝟙")]
    [Arguments("""regexp_matches('𐐨', '\w') AS a, regexp_matches('😀', '\W') AS b, regexp_matches('😀', '\s') AS c""", "True,True,False")]
    [Arguments("regexp_matches('𐐨', '𐐀', 'i') AS a, regexp_matches('𐐀', '𐐨', 'i') AS b, regexp_matches('𐐨', '𐐀') AS c", "True,True,False")]
    [Arguments("regexp_matches('𐐨', '[𐐀-𐐂]', 'i')", "True")]
    [Arguments("regexp_extract_all('😀', 'x*')", "[ ]")]
    [Arguments("regexp_full_match('😀b', '.b')", "True")]
    [Arguments("'a😀b' SIMILAR TO 'a.b'", "True")]
    public async Task WholeCharactersMatch(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>Reversed ranges and incomplete quantifiers of such characters are errors.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("regexp_matches('😀', '[😂-😀]')", "pattern")]
    [Arguments("regexp_matches('😀', '😀{')", "pattern")]
    [Arguments("regexp_matches('😀', '[😀')", "pattern")]
    public async Task InvalidPatternsFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }

    /// <summary>An unpaired surrogate is a character of its own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnpairedSurrogatesAreCharacters()
    {
        const string high = "\uD83D";
        const string pair = $"{high}\uDE00";
        await Assert.That(SqlCharacter.Read(high, 0)).IsEqualTo(high[0]);
        await Assert.That(SqlCharacter.Read($"{high}a", 0)).IsEqualTo(high[0]);
        await Assert.That(SqlCharacter.Read(pair, 0)).IsEqualTo(char.ConvertToUtf32(pair, 0));
        await Assert.That(SqlCharacter.Read(pair, 1)).IsEqualTo(pair[1]);
        await Assert.That(SqlCharacter.Next($"{high}{pair}", 0)).IsEqualTo(1);
    }
}
