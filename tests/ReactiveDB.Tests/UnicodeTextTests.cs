// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Unicode normalization functions.</summary>
public sealed class UnicodeTextTests
{
    /// <summary>Checks canonical forms, marks, supplementary text and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Normalize() => GroupingAssertions.CheckAsync(
            "SELECT strip_accents('mühleisen'), strip_accents('é'), strip_accents('großmøller ł'), strip_accents('😀'), "
            + "strip_accents(''), strip_accents(NULL), nfc_normalize('ardèch'), nfc_normalize('😀'), nfc_normalize(NULL), "
            + "strip_accents('가'), strip_accents('aँ')",
            [["muhleisen", "e", "großmøller ł", "😀", string.Empty, null, "ardèch", "😀", null, "가", "a"]]);

    /// <summary>Rejects invalid argument counts and non-text values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT strip_accents()", "SELECT nfc_normalize('a','b')", "SELECT strip_accents(1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
