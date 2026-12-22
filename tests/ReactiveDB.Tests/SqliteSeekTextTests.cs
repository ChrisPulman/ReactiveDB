// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite seek text ordering across encodings and built-in collations.</summary>
public sealed class SqliteSeekTextTests
{
    /// <summary>Length immediately above the stack allocation threshold.</summary>
    private const int AboveStackLimit = 513;

    /// <summary>Length exercising heap allocated comparison buffers.</summary>
    private const int LongTextLength = 600;

    /// <summary>BINARY follows encoded bytes, including embedded zeros and long values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BinaryUsesDatabaseEncoding()
    {
        foreach (var encoding in new[] { System.Text.Encoding.UTF8, System.Text.Encoding.Unicode, System.Text.Encoding.BigEndianUnicode })
        {
            foreach (var pair in new[]
            {
                (string.Empty, string.Empty),
                (string.Empty, "a"),
                ("a", "ab"),
                ("\u0100", "\u00ff"),
                ("😀", "\ue000"),
                ("a\0b", "a\0c"),
                (new string('a', AboveStackLimit), "a"),
                ("a", new string('a', AboveStackLimit)),
                (new string('a', LongTextLength), $"{new string('a', LongTextLength)}b"),
            })
            {
                var expected = Math.Sign(encoding.GetBytes(pair.Item1).AsSpan().SequenceCompareTo(encoding.GetBytes(pair.Item2)));
                await Assert.That(Math.Sign(SqliteSeekText.Compare(pair.Item1, pair.Item2, "BINARY", encoding))).IsEqualTo(expected);
            }
        }
    }

    /// <summary>NOCASE folds ASCII only, stops at NUL, and resolves ties by UTF-8 byte length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoCaseUsesAsciiAndUtf8Lengths()
    {
        foreach (var encoding in new[] { System.Text.Encoding.UTF8, System.Text.Encoding.Unicode, System.Text.Encoding.BigEndianUnicode })
        {
            foreach (var pair in new[]
            {
                ("AZ", "az", 0),
                ("@", "A", -1),
                ("Z", "[", 1),
                ("Ä", "ä", -1),
                ("a", "B", -1),
                ("b", "A", 1),
                (string.Empty, string.Empty, 0),
                ("A", "aa", -1),
                ("a\0z", "A\0a", 0),
                ("a\0é", "A\0aa", 0),
                ("a\0é", "A\0x", 1),
                ("a\0x", "A\0é", -1),
                (new string('A', LongTextLength), new string('a', LongTextLength), 0),
                (new string('A', LongTextLength), "a", 1),
                ("A", new string('a', LongTextLength), -1),
            })
            {
                await Assert.That(Math.Sign(SqliteSeekText.Compare(pair.Item1, pair.Item2, "NOCASE", encoding))).IsEqualTo(pair.Item3);
            }
        }
    }

    /// <summary>RTRIM removes only trailing U+0020 and orders the remaining UTF-8 bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RtrimUsesOnlyAsciiSpaceAndUtf8Ordering()
    {
        foreach (var encoding in new[] { System.Text.Encoding.UTF8, System.Text.Encoding.Unicode, System.Text.Encoding.BigEndianUnicode })
        {
            foreach (var pair in new[]
            {
                ("a  ", "a", 0),
                (string.Empty, "   ", 0),
                ("a\t", "a", 1),
                ("a\u00a0", "a", 1),
                ("A ", "a ", -1),
                ("\u0100 ", "\u00ff ", 1),
                ("a b ", "ab", -1),
                ($"{new string('a', LongTextLength)} ", new string('a', LongTextLength), 0),
                ("a", new string('a', LongTextLength), -1),
            })
            {
                await Assert.That(Math.Sign(SqliteSeekText.Compare(pair.Item1, pair.Item2, "RTRIM", encoding))).IsEqualTo(pair.Item3);
            }
        }
    }
}
