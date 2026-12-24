// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer window argument validation before processing begins.</summary>
public sealed class IntegerWindowValidationTests
{
    /// <summary>Second fixture value and index.</summary>
    private const int Second = 2;

    /// <summary>Third fixture value.</summary>
    private const int Third = 3;

    /// <summary>Name of the following bound argument.</summary>
    private const string Following = "following";

    /// <summary>Physical input values.</summary>
    private static readonly int[] Values = [1, Second, Third];

    /// <summary>Selection with more logical rows than physical values.</summary>
    private static readonly int[] RepeatedSelection = [Second, Second, 0, 1];

    /// <summary>A narrow selection cannot hide an incomplete physical validity word.</summary>
    /// <returns>The validation assertion.</returns>
    [Test]
    public async Task RequireCompletePhysicalMask()
    {
        const int physicalLength = 65;
        await Assert.That(static () => new IntegerBatch(new int[physicalLength], new ulong[1], new int[1])).Throws<ArgumentException>();
    }

    /// <summary>Both APIs reject negative frame bounds immediately.</summary>
    /// <param name="preceding">Rows before the current row.</param>
    /// <param name="following">Rows after the current row.</param>
    /// <param name="parameter">Expected invalid parameter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1, 0, "preceding")]
    [Arguments(int.MinValue, 0, "preceding")]
    [Arguments(0, -1, Following)]
    [Arguments(0, int.MinValue, Following)]
    public async Task RejectsNegativeBounds(int preceding, int following, string parameter)
    {
        var batch = new IntegerBatch(Values, null, null);
        var destination = new IntegerWindow[Values.Length];
        var sync = await Assert.That(() => batch.WriteWindows(preceding, following, destination)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(sync!.ParamName).IsEqualTo(parameter);

        var started = false;
        var source = Batches(() => started = true);
        var asyncError = await Assert.That(() => source.WindowsAsync(preceding, following, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(asyncError!.ParamName).IsEqualTo(parameter);
        await Assert.That(started).IsFalse();
    }

    /// <summary>Excessive frame widths reject the following argument without overflowing arithmetic.</summary>
    /// <param name="preceding">Rows before the current row.</param>
    /// <param name="following">Rows after the current row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(int.MaxValue, 0)]
    [Arguments(0, int.MaxValue)]
    [Arguments(int.MaxValue, int.MaxValue)]
    public async Task RejectsExcessiveWidth(int preceding, int following)
    {
        var batch = new IntegerBatch(Values, null, null);
        var destination = new IntegerWindow[Values.Length];
        var sync = await Assert.That(() => batch.WriteWindows(preceding, following, destination)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(sync!.ParamName).IsEqualTo(Following);
        var started = false;
        var source = Batches(() => started = true);
        var asyncError = await Assert.That(() => source.WindowsAsync(preceding, following, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(asyncError!.ParamName).IsEqualTo(Following);
        await Assert.That(started).IsFalse();
    }

    /// <summary>The precise array-length boundary is checked before allocating a frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsWidthOneAboveArrayLimit()
    {
        var batch = new IntegerBatch(Values, null, null);
        var destination = new IntegerWindow[Values.Length];
        var sync = await Assert.That(() => batch.WriteWindows(Array.MaxLength, 0, destination)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(sync!.ParamName).IsEqualTo(Following);
        var started = false;
        var source = Batches(() => started = true);
        var asyncError = await Assert.That(() => source.WindowsAsync(Array.MaxLength, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(asyncError!.ParamName).IsEqualTo(Following);
        await Assert.That(started).IsFalse();
    }

    /// <summary>Destination capacity must cover every logical lane.</summary>
    /// <param name="capacity">Number of available output slots.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(Second)]
    public async Task RejectsShortDestination(int capacity)
    {
        var batch = new IntegerBatch(Values, null, null);
        var destination = new IntegerWindow[capacity];
        await Assert.That(() => batch.WriteWindows(0, 0, destination)).Throws<ArgumentException>();
    }

    /// <summary>A repeated selection is checked against its logical rather than physical row count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectionRequiresLogicalCapacity()
    {
        var batch = new IntegerBatch(Values, null, RepeatedSelection);
        var destination = new IntegerWindow[Values.Length];
        await Assert.That(() => batch.WriteWindows(0, 0, destination)).Throws<ArgumentException>();
    }

    /// <summary>Null asynchronous sources are rejected without enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullSource()
    {
        IAsyncEnumerable<IntegerBatch> source = null!;
        await Assert.That(() => source.WindowsAsync(0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Records when an input sequence is actually enumerated.</summary>
    /// <param name="started">Callback invoked when enumeration begins.</param>
    /// <returns>One batch.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches(Action started)
    {
        started();
        await Task.Yield();
        yield return new IntegerBatch(Values, null, null);
    }
}
