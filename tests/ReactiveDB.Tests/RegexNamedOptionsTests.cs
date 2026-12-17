// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named extraction with ordered newline options.</summary>
public sealed class RegexNamedOptionsTests
{
    /// <summary>Checks named groups, missing captures and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NamedOptions()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT struct_extract(regexp_extract('A\nB','(a.b)(x)?',['text','optional'],'is'),'text'), struct_extract(regexp_extract('A\nB','(a.b)(x)?',['text','optional'],'is'),'optional')",
            [["A\nB", string.Empty]]);
        foreach (var flags in new[] { string.Empty, "m", "n", "p", "sm", "sn", "sp" })
        {
            await GroupingAssertions.CheckAsync(
                $"SELECT struct_extract(regexp_extract('a\nb','(a.b)',['text'],'{flags}'),'text')",
                [[string.Empty]]);
        }

        await GroupingAssertions.CheckAsync(
            "SELECT struct_extract(regexp_extract('a\nb','(a.b)',['text'],'ps'),'text'), regexp_extract('a\nb','a.b',0,'s'), struct_extract(regexp_extract('AB','(a)(b)',['first'],'i'),'first')",
            [["a\nb", "a\nb", "A"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT regexp_extract(NULL,'(a)',['x'],'s'), regexp_extract('a',NULL,['x'],'s'), regexp_extract('a','(a)',['x'],NULL)",
            [[null, null, null]]);
    }
}
