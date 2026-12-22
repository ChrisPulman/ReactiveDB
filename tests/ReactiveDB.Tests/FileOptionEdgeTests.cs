// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks literal and option boundaries for file readers.</summary>
public sealed class FileOptionEdgeTests
{
    /// <summary>Recognizes explicit false common options without marking them as CSV-only.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExplicitFalseCommonOptions()
    {
        var options = SqlFileOptions.Parse("['one.csv'], filename=false, hive_partitioning=false, union_by_name=false");
        await Assert.That(options.Paths.Length).IsEqualTo(1);
        await Assert.That(options.Paths[0]).IsEqualTo("one.csv");
        await Assert.That(options.Filename).IsNull();
        await Assert.That(options.HivePartitioning).IsFalse();
        await Assert.That(options.UnionByName).IsFalse();
        await Assert.That(options.HasCsvOptions).IsFalse();
    }

    /// <summary>Retains escaped apostrophes and quoted delimiters in independent options.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task QuotedOptionsPreserveCharacters()
    {
        var options = SqlFileOptions.Parse("'a,b.csv', filename='source''s path', delim=''''");
        await Assert.That(options.Paths[0]).IsEqualTo("a,b.csv");
        await Assert.That(options.Filename).IsEqualTo("source's path");
        await Assert.That(options.Delimiter).IsEqualTo('\'');
        await Assert.That(options.HasCsvOptions).IsTrue();
    }

    /// <summary>Rejects malformed assignments and empty option values.</summary>
    /// <param name="arguments">Invalid reader arguments.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("'a', header : = true")]
    [Arguments("'a', header :=")]
    [Arguments("'a', delim=''")]
    [Arguments("[ ]")]
    public async Task RejectsInvalidOptionBoundaries(string arguments) =>
        await Assert.That(() => SqlFileOptions.Parse(arguments)).Throws<FormatException>();
}
