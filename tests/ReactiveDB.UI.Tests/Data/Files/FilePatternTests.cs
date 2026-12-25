// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks which paths a pattern selects.</summary>
public sealed class FilePatternTests
{
    /// <summary>Wildcards, sets and folders select the same paths as the functions that read the files.</summary>
    /// <param name="pattern">Pattern.</param>
    /// <param name="path">Path.</param>
    /// <param name="isMatch">Whether the pattern selects it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("*.csv", "a.csv", true)]
    [Arguments("*.csv", "below/a.csv", false)]
    [Arguments("**/*.csv", "a.csv", true)]
    [Arguments("**/*.csv", "x/y/a.csv", true)]
    [Arguments("x/**/a.csv", "x/a.csv", true)]
    [Arguments("x/**/a.csv", "y/a.csv", false)]
    [Arguments("a?.csv", "a1.csv", true)]
    [Arguments("a?.csv", "a.csv", false)]
    [Arguments("a[0-9].csv", "a5.csv", true)]
    [Arguments("a[0-9].csv", "ax.csv", false)]
    [Arguments("a[!0-9].csv", "ax.csv", true)]
    [Arguments("a[[]1].csv", "a[1].csv", true)]
    [Arguments("*a*a*a*a*b", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    [Arguments("a.csv", "a.csv", true)]
    public async Task SelectsPaths(string pattern, string path, bool isMatch) => await Assert.That(new FilePattern(pattern).IsMatch(path)).IsEqualTo(isMatch);

    /// <summary>A name with wildcard characters is written so that it selects only itself, and is recognized again as one file.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("plain.csv")]
    [Arguments("data[1].csv")]
    [Arguments("what?*.csv")]
    [Arguments("sales {1}.csv")]
    [Arguments("[[]].csv")]
    public async Task WritesNamesLiterally(string name)
    {
        var literal = FilePattern.Literal(name)[1..^1];
        await Assert.That(FilePattern.Single(literal)).IsEqualTo(name);
        await Assert.That(new FilePattern(literal).IsMatch(name)).IsTrue();
        await Assert.That(new FilePattern(literal).IsMatch($"x{name}")).IsFalse();
        await Assert.That(FilePattern.Single("*.csv")).IsNull();
    }
}
