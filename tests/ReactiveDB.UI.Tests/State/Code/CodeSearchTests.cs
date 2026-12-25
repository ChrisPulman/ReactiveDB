// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks finding and replacing.</summary>
public sealed class CodeSearchTests
{
    /// <summary>Text to search.</summary>
    private const string Text = "SELECT id, Name FROM users AS u\nWHERE id = 12 AND name LIKE 'aaa%' -- id_2\nORDER BY name, id;\n";

    /// <summary>Length of a text on which careless expressions take very long.</summary>
    private const int LongLength = 200_000;

    /// <summary>Share of the long text for an expression without a match, which starts again at every character.</summary>
    private const int Share = 50;

    /// <summary>Longest time for one search on it.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>Regular expressions find the longest or shortest text from the left, as in other tools.</summary>
    /// <param name="pattern">Expression.</param>
    /// <param name="expected">Found texts.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id", "id|id|id|id")]
    [Arguments(@"\bid\b", "id|id|id")]
    [Arguments("a|aa|aaa", "a|a|a|a|a|a")]
    [Arguments("a+?", "a|a|a|a|a|a")]
    [Arguments("a{2}", "aa")]
    [Arguments("a{1,}", "a|a|aaa|a")]
    [Arguments("a{1,2}", "a|a|aa|a|a")]
    [Arguments("(a)(m)?", "am|am|a|a|a|am")]
    [Arguments(@"[^a-z\s]+", "SELECT|,|N|FROM|AS|WHERE|=|12|AND|LIKE|'|%'|--|_2|ORDER|BY|,|;")]
    [Arguments(@"^\w+", "SELECT|WHERE|ORDER")]
    [Arguments(@"\w+$", "u|id_2")]
    [Arguments("^O.*$", "ORDER BY name, id;")]
    [Arguments(@"(\w+)\s*=\s*(\d+)", "id = 12")]
    [Arguments("N(am|ot)e", "Name")]
    [Arguments(@"(?:SELECT|FROM)\s+\S+", "SELECT id,|FROM users")]
    [Arguments("'.*?'", "'aaa%'")]
    [Arguments(@"\u0041\x4E.", "AND")]
    [Arguments("[]%-]", "%|-|-")]
    [Arguments("a{x}|LIKE", "LIKE")]
    [Arguments("x*", "")]
    public async Task FindsExpressions(string pattern, string expected)
    {
        var found = new CodeSearch(pattern, true, false, true).Find(Text, CancellationToken.None);
        await Assert.That(string.Join('|', found.ConvertAll(static match => Text.Substring(match.Start, match.Length)))).IsEqualTo(expected);
    }

    /// <summary>Replacements can use the groups, and plain text is replaced as written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Replaces()
    {
        var groups = new CodeSearch(@"(\w+) = (\d+)", true, false, true).ReplaceAll(Text, "$2 = $1$$", CancellationToken.None);
        await Assert.That(groups.Count).IsEqualTo(1);
        await Assert.That(groups.Text).Contains("WHERE 12 = id$ AND");
        var words = new CodeSearch("id", false, true, false).ReplaceAll(Text, "$1", CancellationToken.None);
        await Assert.That(words.Text).IsEqualTo(Text.Replace("id_2", "#", StringComparison.Ordinal).Replace("id", "$1", StringComparison.Ordinal).Replace("#", "id_2", StringComparison.Ordinal));
        await Assert.That(new CodeSearch("name", true, false, false).Find(Text, CancellationToken.None).Count).IsEqualTo(1 + 1);
        await Assert.That(new CodeSearch("NAME", false, true, true).Find(Text, CancellationToken.None).Count).IsEqualTo(1 + 1 + 1);
        await Assert.That(new CodeSearch("name", false, false, false).Find(Text, CancellationToken.None).Count).IsEqualTo(1 + 1 + 1);
    }

    /// <summary>Wrong expressions explain what is wrong.</summary>
    /// <param name="pattern">Expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(a")]
    [Arguments("a)")]
    [Arguments("[a")]
    [Arguments("*a")]
    [Arguments("a\\")]
    [Arguments("[z-a]")]
    [Arguments("a{2,1}")]
    [Arguments("(?=a)")]
    [Arguments("(a)\\1")]
    [Arguments("(a{1000}){1000}")]
    public async Task RefusesWrongExpressions(string pattern) =>
        await Assert.That(() => new CodeSearch(pattern, true, false, true).Find(Text, CancellationToken.None)).Throws<FormatException>();

    /// <summary>No expression takes much longer than others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task NeedsLimitedTime()
    {
        var text = new string('a', LongLength);
        var started = Stopwatch.GetTimestamp();
        await Assert.That(new CodeSearch("(a+)+b", true, false, true).Find(text[..(LongLength / Share)], CancellationToken.None)).IsEmpty();
        await Assert.That(new CodeSearch("(a|aa)+c?", true, false, true).Find(text, CancellationToken.None)).HasSingleItem();
        await Assert.That(Stopwatch.GetElapsedTime(started)).IsLessThan(Limit);
    }
}
