// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises conservative translation of cross-column SQLite checks.</summary>
public sealed class SqliteNumericCheckSafetyTests
{
    /// <summary>Omits the entire check when any part of its predicate is unsupported.</summary>
    /// <param name="predicate">SQLite predicate containing unsupported or trailing syntax.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("reading >= low AND abs(reading) < high")]
    [Arguments("reading >= low OR abs(reading) < high")]
    [Arguments("reading >= low AND reading < high + 1")]
    [Arguments("reading >= low AND reading + 1 < high")]
    [Arguments("reading >= low AND reading IN (SELECT high FROM readings)")]
    [Arguments("reading >= low AND reading < missing")]
    [Arguments("reading >= low AND reading < 'high OR reading = 0'")]
    [Arguments("reading >= low AND reading < \"high OR reading = 0\"")]
    [Arguments("reading >= low AND reading < [high OR reading = 0]")]
    [Arguments("reading >= low AND reading < `high OR reading = 0`")]
    [Arguments("reading >= low AND reading COLLATE NOCASE < high")]
    [Arguments("reading >= low AND")]
    [Arguments("reading >= low OR")]
    [Arguments("reading >= low trailing")]
    [Arguments("reading >= low; DROP TABLE readings")]
    public async Task OmitsWholeUnsupportedCheck(string predicate)
    {
        var declaration = SqliteNumericCheckPlan.Declare(predicate);
        await Assert.That(declaration.Contains("CHECK", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }
}
