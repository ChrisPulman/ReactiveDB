// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the native keyword catalog against the lexical recognizer.</summary>
public sealed class SqlNativeKeywordsTests
{
    /// <summary>Projects recognized vocabulary and filters absent words.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RecognizedRows()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT keyword_name, keyword_category FROM reactivedb_keywords() WHERE keyword_name = 'SELECT'",
            [["SELECT", "KEYWORD"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT keyword_name FROM reactivedb_keywords() WHERE keyword_name = 'invented_word'",
            []);
        await GroupingAssertions.CheckAsync(
            "SELECT keyword_name FROM reactivedb_keywords() WHERE keyword_name = 'TRUE'",
            [["TRUE"]]);
    }
}
