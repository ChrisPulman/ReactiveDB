// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded column-name regular expressions and wildcard selectors.</summary>
public sealed class NamePatternTests
{
    /// <summary>Nesting beyond the parser limit.</summary>
    private const int ExcessiveDepth = 70;

    /// <summary>Length beyond the accepted pattern size.</summary>
    private const int ExcessiveLength = 513;

    /// <summary>Checks partial matching, alternatives, repetitions and character categories.</summary>
    /// <param name="pattern">Column-name expression.</param>
    /// <param name="column">Matching input column.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("\\w", "-_")]
    [Arguments("\\W", "x_-")]
    [Arguments("\\s", " ")]
    [Arguments("\\t", "\t")]
    [Arguments("\\n", "\n")]
    [Arguments("\\r", "\r")]
    [Arguments("[A-\\_]", "_")]
    [Arguments("^x|a$", "aa")]
    [Arguments("^part", "part_number")]
    [Arguments("part$", "my_part")]
    [Arguments("\\w", "letter")]
    [Arguments("\\W", "letter-")]
    [Arguments("[+-]", "-")]
    [Arguments("(%)", "%")]
    [Arguments("(])", "]")]
    [Arguments("(@)", "@")]
    [Arguments("part", "xpartx")]
    [Arguments("^part$", "part")]
    [Arguments("(left|right)_id", "right_id")]
    [Arguments("ab*c", "ac")]
    [Arguments("ab*c", "abbbc")]
    [Arguments("ab+c", "abbc")]
    [Arguments("ab?c", "ac")]
    [Arguments("ab?c", "abc")]
    [Arguments("a{2}", "aa")]
    [Arguments("a{1,3}", "aaa")]
    [Arguments("a{2,}", "aaaa")]
    [Arguments("a{0}", "column")]
    [Arguments("[a-c]+", "abc")]
    [Arguments("[^a]+", "bbb")]
    [Arguments("[a-]+", "a-a")]
    [Arguments("\\w+\\d", "item2")]
    [Arguments("\\W", "-")]
    [Arguments("\\D", "name")]
    [Arguments("\\S", "name")]
    [Arguments("[\\d]+", "123")]
    [Arguments("a.c", "abc")]
    [Arguments("(a*)*b", "aaab")]
    [Arguments("()a", "a")]
    [Arguments("a|", "column")]
    [Arguments("\\.", "a.b")]
    public async Task MatchesSupportedPatterns(string pattern, string column)
    {
        var columns = new Dictionary<string, Func<int, object?>> { [column] = static value => value };
        var sql = $"SELECT COLUMNS('{pattern}') AS 'selected' FROM input";
        var row = await Rows().QuerySql(sql, columns).SingleAsync();
        await Assert.That(row.ContainsKey("selected")).IsTrue();
        await Assert.That(row.Count).IsEqualTo(1);
    }

    /// <summary>Checks capture aliases, greedy matching and optional unmatched groups.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PreservesCaptureGroups()
    {
        const string sql = "SELECT COLUMNS('^(.*)_(id|name)(x)?$') AS 'picked_\\2_\\1_\\3'"
            + " FROM (VALUES (1, 2)) t(user_id, user_name)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.ContainsKey("picked_id_user_")).IsTrue();
        await Assert.That(row.ContainsKey("picked_name_user_")).IsTrue();
    }

    /// <summary>Checks wildcard syntax and whole-name matching.</summary>
    /// <param name="selector">Wildcard selector.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("* GLOB 'user\\_id'")]
    [Arguments("* GLOB 'user_*'")]
    [Arguments("* GLOB 'user_??'")]
    [Arguments("* GLOB 'user_[i-j]d'")]
    [Arguments("* GLOB 'user_[!x]d'")]
    [Arguments("* GLOB 'user_[^x]d'")]
    [Arguments("* SIMILAR TO 'user_.*'")]
    [Arguments("* SIMILAR TO 'user_(id|name)'")]
    public async Task MatchesWholeNames(string selector)
    {
        var sql = $"SELECT {selector} FROM (VALUES (1, 2)) t(user_id, other_user_id)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.ContainsKey("user_id")).IsTrue();
        await Assert.That(row.ContainsKey("other_user_id")).IsFalse();
    }

    /// <summary>Rejects malformed or unsupported regular-expression syntax deterministically.</summary>
    /// <param name="pattern">Invalid expression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("(")]
    [Arguments(")")]
    [Arguments("[")]
    [Arguments("[]")]
    [Arguments("[z-a]")]
    [Arguments("\\")]
    [Arguments("\\q")]
    [Arguments("\\1")]
    [Arguments("+")]
    [Arguments("?")]
    [Arguments("}")]
    [Arguments("{")]
    [Arguments("*")]
    [Arguments("a**")]
    [Arguments("a{2,1}")]
    [Arguments("a{5000}")]
    [Arguments("a{,2}")]
    [Arguments("a{1")]
    [Arguments("a{1x}")]
    [Arguments("(?=a)")]
    public async Task RejectsInvalidPatterns(string pattern)
    {
        var sql = $"SELECT COLUMNS('{pattern}') FROM (VALUES (1)) t(a)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Limits parser recursion and input pattern size.</summary>
    /// <param name="nested">Whether to exercise the nesting limit.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BoundsPatternSize(bool nested)
    {
        var pattern = nested ? $"{new string('(', ExcessiveDepth)}a{new string(')', ExcessiveDepth)}" : new string('a', ExcessiveLength);
        var sql = $"SELECT COLUMNS('{pattern}') FROM (VALUES (1)) t(a)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Prevents unbounded work on long labels and repeated matches.</summary>
    /// <param name="length">Mapped name length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(4097)]
    [Arguments(600)]
    public async Task WorkLimits(int length)
    {
        var columns = new Dictionary<string, Func<int, object?>> { [new string('a', length)] = static value => value };
        const string sql = "SELECT COLUMNS('^.*a.*b|a') FROM input";
        await Assert.That(() => Rows().QuerySql(sql, columns)).Throws<FormatException>();
    }

    /// <summary>Supplies one mapped row.</summary>
    /// <returns>The input row.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
    }
}
