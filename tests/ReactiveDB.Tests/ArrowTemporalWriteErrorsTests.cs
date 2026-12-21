// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates temporal values written to Arrow IPC streams and files.</summary>
public sealed class ArrowTemporalWriteErrorsTests
{
    /// <summary>Rejects DateTime values with a kind that cannot be represented as an unzoned timestamp.</summary>
    /// <param name="file">Whether to write a file.</param>
    /// <param name="kind">The unsupported DateTime kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, DateTimeKind.Utc)]
    [Arguments(false, DateTimeKind.Local)]
    [Arguments(true, DateTimeKind.Utc)]
    [Arguments(true, DateTimeKind.Local)]
    public async Task RejectsZonedDateTime(bool file, DateTimeKind kind)
    {
        var value = new DateTime(2020, 1, 1, 0, 0, 0, kind);
        await AssertRejectedAsync(value, typeof(DateTime), file);
    }

    /// <summary>Rejects timestamps and durations that would lose sub-microsecond ticks.</summary>
    /// <param name="file">Whether to write a file.</param>
    /// <param name="example">The temporal example to write.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(false, 1)]
    [Arguments(false, 2)]
    [Arguments(false, 3)]
    [Arguments(true, 0)]
    [Arguments(true, 1)]
    [Arguments(true, 2)]
    [Arguments(true, 3)]
    public async Task RejectsSubMicrosecondValues(bool file, int example)
    {
        const int positiveDuration = 2;
        object value = example switch
        {
            0 => new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddTicks(1),
            1 => new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(1),
            positiveDuration => TimeSpan.FromTicks(1),
            _ => TimeSpan.FromTicks(-1),
        };
        await AssertRejectedAsync(value, value.GetType(), file);
    }

    /// <summary>Writes one invalid value and checks that it is rejected.</summary>
    /// <param name="value">Value to write.</param>
    /// <param name="type">Column type.</param>
    /// <param name="file">Whether to write a file.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(object value, Type type, bool file)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = value }];
        var schema = new Dictionary<string, Type> { ["v"] = type };
        await using var output = new MemoryStream();
        if (file)
        {
            await Assert.That(async () => await ArrowIpc.WriteFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<ArgumentException>();
        }
        else
        {
            await Assert.That(async () => await ArrowIpc.WriteStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None)).Throws<ArgumentException>();
        }
    }
}
