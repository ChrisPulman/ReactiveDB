// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lexical timezone selection around extended and compact years.</summary>
public sealed class SqlDateZoneSelectionYearTests
{
    /// <summary>Finds the zone without consuming extended year or neighboring literal text.</summary>
    /// <param name="format">Timestamp layout.</param>
    /// <param name="text">Timestamp text.</param>
    /// <param name="zone">Expected timezone token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("%Y-%m-%d %z", "-0001-01-02 +01", "+01")]
    [Arguments("%Y-%m-%d %z", "10000-01-02 +01:30", "+01:30")]
    [Arguments("%Y-%m-%d %z", "-10000-01-02 +01", "+01")]
    [Arguments("%Y-%m-%d %Z", "123456-01-02 UTC", "UTC")]
    [Arguments("%Y-%m-%d %Z", "-123456-01-02 UTC", "UTC")]
    [Arguments("%x %z", "-0001-01-02 +00", "+00")]
    [Arguments("%x %Z", "10000-01-02 UTC", "UTC")]
    [Arguments("%x %z", "123456-01-02 -0230", "-0230")]
    [Arguments("%c %z", "-0001-01-02 03:04:05 +00", "+00")]
    [Arguments("%c %Z", "10000-01-02 03:04:05 UTC", "UTC")]
    [Arguments("%c %z", "-123456-01-02 03:04:05 +01", "+01")]
    [Arguments("%z %Y-%m-%d", "+01 -0001-01-02", "+01")]
    [Arguments("%z%Y", "+0110000", "+01")]
    [Arguments("%Z %x", "UTC 10000-01-02", "UTC")]
    [Arguments("%Z %c", "UTC -123456-01-02 03:04:05", "UTC")]
    [Arguments("%Y%m%d%z", "20240102+01", "+01")]
    [Arguments("%Y%m%d%Z", "-00010102UTC", "UTC")]
    [Arguments("%Z%Y%m%d", "UTC20240102", "UTC")]
    [Arguments("%Z-%Y", "UTC--0001", "UTC")]
    [Arguments("%Zfoo%x", "UTCfoo10000-01-02", "UTC")]
    [Arguments("%z01%x", "+010110000-01-02", "+01")]
    [Arguments("%xUTC%zEND", "10000-01-02UTC+01END", "+01")]
    public async Task SelectsZoneByLayout(string format, string text, string zone)
    {
        var directive = format.IndexOf("%z", StringComparison.Ordinal);
        if (directive < 0)
        {
            directive = format.IndexOf("%Z", StringComparison.Ordinal);
        }

        var selected = new SqlDateZoneSelection(format, directive).Find(text);
        await Assert.That(selected.HasValue).IsTrue();
        var (start, length) = selected.GetValueOrDefault();
        await Assert.That(start).IsEqualTo(text.IndexOf(zone, StringComparison.Ordinal));
        await Assert.That(text[start..(start + length)]).IsEqualTo(zone);
    }

    /// <summary>Nonmatching literal or year widths do not produce a timezone range.</summary>
    /// <param name="format">Timestamp layout.</param>
    /// <param name="text">Mismatching input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("%Y-%m-%d %z", "1234567-01-02 +01")]
    [Arguments("%x %Z", "1234567-01-02 UTC")]
    [Arguments("%c %z", "123-01-02 03:04:05 +01")]
    [Arguments("%Zfoo%x", "UTCbar10000-01-02")]
    [Arguments("%xUTC%zEND", "10000-01-02UTC+01OTHER")]
    public async Task RejectsNonmatchingLayout(string format, string text)
    {
        var directive = format.IndexOf("%z", StringComparison.Ordinal);
        if (directive < 0)
        {
            directive = format.IndexOf("%Z", StringComparison.Ordinal);
        }

        await Assert.That(new SqlDateZoneSelection(format, directive).Find(text)).IsNull();
    }
}
