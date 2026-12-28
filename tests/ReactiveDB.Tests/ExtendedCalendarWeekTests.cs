// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extended-year calendar week parsing.</summary>
public sealed class ExtendedCalendarWeekTests
{
    /// <summary>Resolves Sunday and Monday weeks, including week zero and dates across calendar years.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="format">Week layout.</param>
    /// <param name="expected">Timestamp text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000", "%G", "12000-01-03 00:00:00")]
    [Arguments("12000-01", "%Y-%U", "12000-01-02 00:00:00")]
    [Arguments("12000-01", "%Y-%W", "12000-01-03 00:00:00")]
    [Arguments("0000-01", "%G-%V", "0001-01-03 00:00:00 BC")]
    [Arguments("9999-52-7", "%G-%V-%u", "10000-01-02 00:00:00")]
    [Arguments("0001-00-1", "%Y-%W-%w", "0001-12-25 00:00:00 BC")]
    [Arguments("12000-00-0", "%Y-%U-%w", "11999-12-26 00:00:00")]
    [Arguments("12000-00-6", "%Y-%U-%w", "12000-01-01 00:00:00")]
    [Arguments("12000-01-0", "%Y-%U-%w", "12000-01-02 00:00:00")]
    [Arguments("12000-53-0", "%Y-%U-%w", "12000-12-31 00:00:00")]
    [Arguments("12000-00-1", "%Y-%W-%w", "11999-12-27 00:00:00")]
    [Arguments("12000-00-0", "%Y-%W-%w", "12000-01-02 00:00:00")]
    [Arguments("12000-01-1", "%Y-%W-%w", "12000-01-03 00:00:00")]
    [Arguments("12000-53-1", "%Y-%W-%w", "12001-01-01 00:00:00")]
    [Arguments("10000-00-7", "%Y-%U-%u", "9999-12-26 00:00:00")]
    [Arguments("12000-00-6 +01", "%Y-%U-%w %z", "11999-12-31 23:00:00+00:00")]
    [Arguments("12000-01-1 -0230", "%Y-%W-%w %z", "12000-01-03 02:30:00+00:00")]
    [Arguments("12000-53-1 +00", "%Y-%W-%w %z", "12001-01-01 00:00:00+00:00")]
    public async Task WeekDates(string text, string format, string expected)
    {
        var sql = $"SELECT strptime('{text}','{format}')::VARCHAR AS strict, try_strptime('{text}','{format}')::VARCHAR AS tolerant";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["strict"]).IsEqualTo(expected);
        await Assert.That(row["tolerant"]).IsEqualTo(expected);
    }

    /// <summary>Rejects malformed or conflicting week fields in strict and tolerant parsing, with and without offsets.</summary>
    /// <param name="text">Invalid input.</param>
    /// <param name="format">Input layout.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-54-0", "%Y-%U-%w")]
    [Arguments("9999-53-7", "%G-%V-%u")]
    [Arguments("12000-01-7", "%Y-%W-%w")]
    [Arguments("12000-01-0", "%Y-%W-%u")]
    [Arguments("12000-xx-1", "%Y-%U-%w")]
    [Arguments("12000-01-01-0", "%Y-%U-%W-%w")]
    [Arguments("12000-01-0-1", "%Y-%U-%w-%w")]
    [Arguments("12000-01-0-1", "%Y-%U-%w-%u")]
    [Arguments("12000-01-0-01", "%Y-%U-%w-%m")]
    [Arguments("12000-01-0-01", "%Y-%W-%w-%d")]
    [Arguments("12000-01-0-001", "%Y-%U-%w-%j")]
    [Arguments("12000-01-0", "%G-%U-%w")]
    [Arguments("12000-01-1", "%Y-%V-%u")]
    public async Task InvalidWeek(string text, string format)
    {
        foreach (var suffix in new[] { false, true })
        {
            var args = suffix ? $"('{text} +00','{format} %z')" : $"('{text}','{format}')";
            var row = await new Database().Current.QuerySql($"SELECT try_strptime{args} AS v", CancellationToken.None).SingleAsync();
            await Assert.That(row["v"]).IsNull();
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT strptime{args}", CancellationToken.None).SingleAsync())
                .Throws<FormatException>();
        }
    }
}
