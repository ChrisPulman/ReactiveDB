// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Future logical annotations preserve physical values and strict validation.</summary>
public sealed class ParquetFutureLogicalTests
{
    /// <summary>Binary physical identifier.</summary>
    private const int BinaryType = 6;

    /// <summary>Logical metadata identifier.</summary>
    private const int LogicalField = 10;

    /// <summary>ASCII uppercase A.</summary>
    private const byte LetterA = 65;

    /// <summary>Checks unknown annotations, legacy fallback and malformed metadata.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task FutureLogicalFallback()
    {
        var bytes = new byte[] { 255, 0 };
        object?[] values = [bytes, null];
        var field = Field();
        Parquet.ReadUuidOrConvert(field, BinaryType, 0, values);
        await Assert.That(values[0]).IsSameReferenceAs(bytes);
        await Assert.That(values[1]).IsNull();
        await Assert.That(field.ContainsKey(LogicalField)).IsTrue();
        field[6] = 0L;
        object?[] text = [new byte[] { LetterA }];
        Parquet.ReadUuidOrConvert(field, BinaryType, 0, text);
        await Assert.That(text[0]).IsEqualTo("A");
        await Assert.That(Parquet.ReadFutureLogical(new(), 1, [])).IsFalse();
        await Assert.That(Parquet.ReadFutureLogical(new() { [10] = new Dictionary<int, object>() }, 1, [])).IsFalse();
        await Assert.That(Parquet.ReadFutureLogical(new() { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } }, 1, [])).IsFalse();
        await Assert.That(static () => Parquet.ReadFutureLogical(null!, 1, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadFutureLogical(Field(), 1, null!)).Throws<ArgumentNullException>();
        var malformed = Field();
        ((Dictionary<int, object>)malformed[10])[2555] = 1L;
        await Assert.That(() => Parquet.ReadFutureLogical(malformed, 1, [])).Throws<FormatException>();
        var multiple = Field();
        ((Dictionary<int, object>)multiple[10])[2556] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadUuidOrConvert(multiple, 1, 0, [])).Throws<FormatException>();
        var uuid = new Dictionary<int, object> { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } };
        await Assert.That(() => Parquet.ReadUuidOrConvert(uuid, 1, 0, [])).Throws<FormatException>();
    }

    /// <summary>Creates a synthetic future union annotation.</summary>
    /// <returns>The schema metadata.</returns>
    private static Dictionary<int, object> Field() => new() { [10] = new Dictionary<int, object> { [2555] = new Dictionary<int, object>() } };
}
