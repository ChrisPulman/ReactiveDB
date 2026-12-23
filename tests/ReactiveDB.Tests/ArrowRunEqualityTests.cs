// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact equality of run-end encoded value snapshots.</summary>
public sealed class ArrowRunEqualityTests
{
    /// <summary>A half-precision NaN payload.</summary>
    private const short HalfNanBits = 0x7e01;

    /// <summary>A different half-precision NaN payload.</summary>
    private const short OtherHalfNanBits = 0x7e02;

    /// <summary>A single-precision NaN payload.</summary>
    private const int SingleNanBits = 0x7fc00001;

    /// <summary>A different single-precision NaN payload.</summary>
    private const int OtherSingleNanBits = 0x7fc00002;

    /// <summary>A double-precision NaN payload.</summary>
    private const long DoubleNanBits = 0x7ff8000000000001;

    /// <summary>A different double-precision NaN payload.</summary>
    private const long OtherDoubleNanBits = 0x7ff8000000000002;

    /// <summary>A representative scalar value.</summary>
    private const int Scalar = 42;

    /// <summary>A different scalar value.</summary>
    private const int OtherScalar = 43;

    /// <summary>A representative field name.</summary>
    private const string Field = "field";

    /// <summary>A second field name.</summary>
    private const string OtherField = "other";

    /// <summary>The second byte of the representative binary value.</summary>
    private const byte SecondByte = 2;

    /// <summary>A different second byte.</summary>
    private const byte DifferentByte = 3;

    /// <summary>A matching binary snapshot.</summary>
    private static readonly byte[] BinaryCopy = [1, SecondByte];

    /// <summary>A binary snapshot with a changed byte.</summary>
    private static readonly byte[] BinaryChanged = [1, DifferentByte];

    /// <summary>A shorter binary snapshot.</summary>
    private static readonly byte[] BinaryShort = [1];

    /// <summary>A second, equal one-byte snapshot.</summary>
    private static readonly byte[] BinaryShortCopy = [1];

    /// <summary>A different one-byte snapshot.</summary>
    private static readonly byte[] BinaryOther = [SecondByte];

    /// <summary>A list used when a different payload type is required.</summary>
    private static readonly object?[] ScalarList = [Scalar];

    /// <summary>A list used when a different binary payload type is required.</summary>
    private static readonly object?[] BinaryAsList = [1, SecondByte];

    /// <summary>A list shorter than the representative nested list.</summary>
    private static readonly object?[] ShortList = [null];

    /// <summary>Checks reference, null, ordinary scalar, and scalar type equality.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesReferencesAndScalars()
    {
        object value = new();
        await Assert.That(ArrowIpc.SameRun(value, value)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(null, null)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(null, value)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, null)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(Scalar, Scalar)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(Scalar, OtherScalar)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(Scalar, (long)Scalar)).IsFalse();
    }

    /// <summary>Floating-point values compare by bits, including NaN payloads and signed zeros.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesFloatingPointBits()
    {
        var halfNan = BitConverter.Int16BitsToHalf(HalfNanBits);
        var singleNan = BitConverter.Int32BitsToSingle(SingleNanBits);
        var doubleNan = BitConverter.Int64BitsToDouble(DoubleNanBits);
        await Assert.That(ArrowIpc.SameRun(halfNan, BitConverter.Int16BitsToHalf(HalfNanBits))).IsTrue();
        await Assert.That(ArrowIpc.SameRun(halfNan, BitConverter.Int16BitsToHalf(OtherHalfNanBits))).IsFalse();
        await Assert.That(ArrowIpc.SameRun(Half.Zero, -Half.Zero)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(halfNan, singleNan)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(singleNan, BitConverter.Int32BitsToSingle(SingleNanBits))).IsTrue();
        await Assert.That(ArrowIpc.SameRun(singleNan, BitConverter.Int32BitsToSingle(OtherSingleNanBits))).IsFalse();
        await Assert.That(ArrowIpc.SameRun(0F, -0F)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(singleNan, doubleNan)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(doubleNan, BitConverter.Int64BitsToDouble(DoubleNanBits))).IsTrue();
        await Assert.That(ArrowIpc.SameRun(doubleNan, BitConverter.Int64BitsToDouble(OtherDoubleNanBits))).IsFalse();
        await Assert.That(ArrowIpc.SameRun(0D, -0D)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(doubleNan, singleNan)).IsFalse();
    }

    /// <summary>Timestamps with the same instant require matching offsets.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesTimestampRepresentation()
    {
        var instant = DateTimeOffset.UnixEpoch;
        var shifted = instant.ToOffset(TimeSpan.FromHours(1));
        await Assert.That(ArrowIpc.SameRun(instant, DateTimeOffset.UnixEpoch)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(instant, shifted)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(instant, instant.AddTicks(1))).IsFalse();
        await Assert.That(ArrowIpc.SameRun(instant, instant.DateTime)).IsFalse();
    }

    /// <summary>Binary snapshots compare contents and lengths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesBinaryContents()
    {
        byte[] value = [1, SecondByte];
        await Assert.That(ArrowIpc.SameRun(value, BinaryCopy)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(value, BinaryChanged)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, BinaryShort)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, BinaryAsList)).IsFalse();
    }

    /// <summary>Lists compare recursively in order and require matching lengths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesListsRecursively()
    {
        object?[] value = [null, new byte[] { 1 }, new object?[] { Scalar }];
        object?[] copy = [null, new byte[] { 1 }, new object?[] { Scalar }];
        object?[] changed = [null, new byte[] { 1 }, new object?[] { OtherScalar }];
        await Assert.That(ArrowIpc.SameRun(value, copy)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(value, changed)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, ShortList)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, BinaryShort)).IsFalse();
    }

    /// <summary>Struct fields compare by ordinal name and recursive value, independent of insertion order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesStructFields()
    {
        var value = new Dictionary<string, object?> { [Field] = new byte[] { 1 }, [OtherField] = Scalar };
        var copy = new Dictionary<string, object?> { [OtherField] = Scalar, [Field] = new byte[] { 1 } };
        var changed = new Dictionary<string, object?> { [Field] = BinaryOther, [OtherField] = Scalar };
        var renamed = new Dictionary<string, object?> { ["FIELD"] = new byte[] { 1 }, [OtherField] = Scalar };
        var insensitive = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["FIELD"] = new byte[] { 1 }, [OtherField] = Scalar };
        await Assert.That(ArrowIpc.SameRun(value, copy)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(value, changed)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, renamed)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, insensitive)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, new Dictionary<string, object?>())).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, ScalarList)).IsFalse();
    }

    /// <summary>Map entries compare keys and values recursively in order.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesOrderedMapEntries()
    {
        KeyValuePair<object, object?>[] value = [new(Field, BinaryShort), new(OtherField, Scalar)];
        KeyValuePair<object, object?>[] copy = [new(Field, BinaryShortCopy), new(OtherField, Scalar)];
        KeyValuePair<object, object?>[] changedKey = [new(OtherField, BinaryShortCopy), new(Field, Scalar)];
        KeyValuePair<object, object?>[] changedValue = [new(Field, BinaryOther), new(OtherField, Scalar)];
        KeyValuePair<object, object?>[] shorter = [new(Field, BinaryShortCopy)];
        await Assert.That(ArrowIpc.SameRun(value, copy)).IsTrue();
        await Assert.That(ArrowIpc.SameRun(value, changedKey)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, changedValue)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, shorter)).IsFalse();
        await Assert.That(ArrowIpc.SameRun(value, ScalarList)).IsFalse();
    }
}
