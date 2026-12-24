// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed text and nullable integer keys in the lane set.</summary>
public sealed class IntegerSetTextMixedTests
{
    /// <summary>Compares all mixed boundary keys and repeats against a structural set.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task Accept_MixedTextAndIntegerKeys_MatchesHashSet()
    {
        const int width = 3;
        const int lastKey = width - 1;
        const int growthRows = 4_097;
        var lanes = new SqlIntegerSetLanes(width);
        var expected = new HashSet<(string? First, long? Number, string? Last)>();
        var generated = new List<(string? First, long? Number, string? Last)>();
        string?[] textValues = [null, string.Empty, "a", "A", "same", "\0", "é", "e\u0301", "😀"];
        long?[] numbers = [null, 0, 1, -1, long.MinValue, long.MaxValue];

        foreach (var first in textValues)
        {
            foreach (var number in numbers)
            {
                foreach (var last in textValues)
                {
                    generated.Add((first, number, last));
                }
            }
        }

        for (var index = 0; index < growthRows; index++)
        {
            generated.Add(($"first-{index}", index, $"last-{index}"));
        }

        foreach (var row in generated)
        {
            lanes.SetText(0, row.First);
            lanes.Key[1] = (row.Number.HasValue, row.Number ?? long.MaxValue);
            lanes.SetText(lastKey, row.Last);
            await Assert.That(lanes.Accept()).IsEqualTo(expected.Add(row));
        }

        foreach (var row in generated)
        {
            lanes.SetText(0, Copy(row.First));
            lanes.Key[1] = (row.Number.HasValue, row.Number ?? long.MinValue);
            lanes.SetText(lastKey, Copy(row.Last));
            await Assert.That(lanes.Accept()).IsEqualTo(expected.Add(row));
        }
    }

    /// <summary>Creates another string instance when the input is not null.</summary>
    /// <param name="value">The text to copy.</param>
    /// <returns>The copied text or null.</returns>
    private static string? Copy(string? value) => value is null ? null : new string(value.ToCharArray());
}
