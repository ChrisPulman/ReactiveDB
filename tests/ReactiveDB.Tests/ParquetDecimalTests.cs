// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Decimal signed scaling checks.</summary>
public sealed class ParquetDecimalTests
{
    /// <summary>Two wire units.</summary>
    private const int Two = 2;

    /// <summary>Example unscaled integer.</summary>
    private const int Example = 123;

    /// <summary>Decimal radix.</summary>
    private const int Ten = 10;

    /// <summary>Positive scaled example.</summary>
    private const decimal Positive = 1.23M;

    /// <summary>Negative scaled example.</summary>
    private const decimal Negative = -1.23M;

    /// <summary>One hundred scaling factor.</summary>
    private const decimal Hundred = 100M;

    /// <summary>One hundredth.</summary>
    private const decimal Hundredth = 0.01M;

    /// <summary>Smallest representable positive decimal.</summary>
    private const decimal Smallest = 0.0000000000000000000000000001M;

    /// <summary>Checks decimal physical representations and nulls.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SignedScaling()
    {
        const int binaryType = 6;
        const int precision = 9;
        object?[] integers = [Example, -Example, null];
        await Assert.That(Parquet.ReadDecimal(Field(precision), 1, integers)).IsTrue();
        await Assert.That(integers[0]).IsEqualTo(Positive);
        await Assert.That(integers[1]).IsEqualTo(Negative);
        await Assert.That(integers[Two]).IsNull();
        object?[] bytes = [Convert.FromHexString("FF85"), Convert.FromHexString("007B")];
        await Assert.That(Parquet.ReadDecimal(Field(precision), binaryType, bytes)).IsTrue();
        await Assert.That(bytes[0]).IsEqualTo(Negative);
        await Assert.That(bytes[1]).IsEqualTo(Positive);
        object?[] longs = [-123L];
        await Assert.That(Parquet.ReadDecimal(Field(precision), Two, longs)).IsTrue();
        await Assert.That(longs[0]).IsEqualTo(Negative);
    }

    /// <summary>Checks logical annotations, exact boundaries and malformed inputs.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task AnnotationsAndBoundaries()
    {
        const int widePrecision = 29;
        const int bytesType = 6;
        const int fixedType = 7;
        const int scaleField = 7;
        const int precisionField = 8;
        const int logicalField = Ten;
        const int decimalType = 5;
        const int convertedField = 6;
        await Assert.That(static () => Parquet.ReadDecimal(null!, 1, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadDecimal(new(), 1, null!)).Throws<ArgumentNullException>();
        await Assert.That(Parquet.ReadDecimal(new(), 1, [])).IsFalse();
        await Assert.That(Parquet.ReadDecimal(new() { [logicalField] = new Dictionary<int, object>() }, 1, [])).IsFalse();
        var logical = new Dictionary<int, object> { [logicalField] = new Dictionary<int, object> { [decimalType] = new Dictionary<int, object> { [1] = Two, [Two] = widePrecision } }, };
        object?[] maximum = [Convert.FromHexString("00FFFFFFFFFFFFFFFFFFFFFFFF")];
        await Assert.That(Parquet.ReadDecimal(logical, bytesType, maximum)).IsTrue();
        await Assert.That(maximum[0]).IsEqualTo(decimal.MaxValue / Hundred);
        var fixedField = Field(Two);
        fixedField[Two] = 1;
        object?[] fixedValues = [new byte[] { 1 }];
        await Assert.That(Parquet.ReadDecimal(fixedField, fixedType, fixedValues)).IsTrue();
        await Assert.That(fixedValues[0]).IsEqualTo(Hundredth);
        logical[convertedField] = 0;
        await Assert.That(() => Parquet.ReadDecimal(logical, bytesType, [])).Throws<FormatException>();
        _ = logical.Remove(convertedField);
        logical[scaleField] = 1;
        await Assert.That(() => Parquet.ReadDecimal(logical, bytesType, [])).Throws<FormatException>();
        logical[scaleField] = Two;
        logical[precisionField] = 1;
        await Assert.That(() => Parquet.ReadDecimal(logical, bytesType, [])).Throws<FormatException>();
    }

    /// <summary>Rejects malformed metadata and physical values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidValues()
    {
        const int widePrecision = 29;
        const int logicalField = Ten;
        const int fixedType = 7;
        const int bytesType = 6;
        var fixedField = Field(Two);
        var conflict = Field(Two);
        conflict[logicalField] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadDecimal(conflict, 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(0), 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(1), 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(widePrecision), 1, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(widePrecision), Two, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(Two), 0, [])).Throws<FormatException>();
        fixedField[Two] = 0;
        await Assert.That(() => Parquet.ReadDecimal(fixedField, fixedType, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(Two), 1, [Example])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(Two), 1, [1L])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDecimal(Field(Two), bytesType, [Array.Empty<byte>()])).Throws<FormatException>();
    }

    /// <summary>Accepts exact reductions and keeps values beyond CLR decimal capacity as exact SQL decimals.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task ExactRepresentation()
    {
        const int binaryType = 6;
        const int scaleField = 7;
        const int precision = 38;
        const int excessiveScale = 29;
        var field = Field(precision);
        field[scaleField] = excessiveScale;
        object?[] exact = [new byte[] { 0 }, new byte[] { Ten }];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, exact)).IsTrue();
        await Assert.That(exact[0]).IsEqualTo(0M);
        await Assert.That(exact[1]).IsEqualTo(Smallest);
        object?[] fine = [new byte[] { 1 }];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, fine)).IsTrue();
        await Assert.That(fine[0]).IsEqualTo(new SqlExactDecimal(1, excessiveScale));
        field[scaleField] = 0;
        object?[] wide = [Convert.FromHexString("01000000000000000000000000")];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, wide)).IsTrue();
        await Assert.That(wide[0]).IsEqualTo(new SqlExactDecimal((Int128)decimal.MaxValue + 1, 0));
        field[scaleField] = 1;
        object?[] large = [Convert.FromHexString("09FFFFFFFFFFFFFFFFFFFFFFF6")];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, large)).IsTrue();
        await Assert.That(large[0]).IsEqualTo(decimal.MaxValue);
        field[scaleField] = -1;
        await Assert.That(() => Parquet.ReadDecimal(field, binaryType, [])).Throws<FormatException>();
        _ = field.Remove(scaleField);
        await Assert.That(Parquet.ReadDecimal(field, binaryType, [])).IsTrue();
        const int precisionField = 8;
        _ = field.Remove(precisionField);
        await Assert.That(() => Parquet.ReadDecimal(field, binaryType, [])).Throws<FormatException>();
        field[precisionField] = long.MaxValue;
        await Assert.That(() => Parquet.ReadDecimal(field, binaryType, [])).Throws<FormatException>();
        var fixedField = Field(precision);
        fixedField[Two] = 1;
        await Assert.That(() => Parquet.ReadDecimal(fixedField, scaleField, [])).Throws<FormatException>();
        fixedField[Two] = int.MaxValue;
        await Assert.That(() => Parquet.ReadDecimal(fixedField, scaleField, [])).Throws<FormatException>();
    }

    /// <summary>Checks agreement and malformed logical unions.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task LogicalAgreement()
    {
        const int logicalField = Ten;
        const int decimalType = 5;
        const int precisionField = 8;
        const int scaleField = 7;
        const int precision = 9;
        var field = Field(precision);
        var union = new Dictionary<int, object> { [decimalType] = new Dictionary<int, object> { [1] = Two, [Two] = precision }, };
        field[logicalField] = union;
        await Assert.That(Parquet.ReadDecimal(field, 1, [1])).IsTrue();
        _ = field.Remove(precisionField);
        _ = field.Remove(scaleField);
        await Assert.That(Parquet.ReadDecimal(field, 1, [])).IsTrue();
        union[1] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadDecimal(field, 1, [])).Throws<FormatException>();
        _ = union.Remove(1);
        union[decimalType] = 1;
        await Assert.That(() => Parquet.ReadDecimal(field, 1, [])).Throws<FormatException>();
    }

    /// <summary>Bounds precision and binary magnitude before expansion.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task BoundedBinary()
    {
        const int binaryType = 6;
        const int supportedPrecision = 38;
        const int unsupportedPrecision = 39;
        const int oversizedBytes = 1_048_576;
        const int lastByte = oversizedBytes - 1;
        const int scaleField = 7;
        var field = Field(supportedPrecision);
        var large = new byte[oversizedBytes];
        large[0] = 1;
        await Assert.That(() => Parquet.ReadDecimal(field, binaryType, [large])).Throws<FormatException>();
        large[0] = 0;
        large[lastByte] = 1;
        object?[] extended = [large];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, extended)).IsTrue();
        await Assert.That(extended[0]).IsEqualTo(Hundredth);
        Array.Fill(large, byte.MaxValue);
        extended = [large];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, extended)).IsTrue();
        await Assert.That(extended[0]).IsEqualTo(-Hundredth);
        await Assert.That(static () => Parquet.ReadDecimal(Field(unsupportedPrecision), binaryType, [])).Throws<FormatException>();
        field[scaleField] = supportedPrecision;
        object?[] tiny = [new byte[] { 1 }];
        await Assert.That(Parquet.ReadDecimal(field, binaryType, tiny)).IsTrue();
        await Assert.That(tiny[0]).IsEqualTo(new SqlExactDecimal(1, supportedPrecision));
    }

    /// <summary>Preserves required sign bytes on positive and negative values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SignBytes()
    {
        const int binaryType = 6;
        const int precision = 9;
        const decimal positiveBoundary = 1.28M;
        const decimal negativeBoundary = -2.56M;
        object?[] values = [Convert.FromHexString("0080"), Convert.FromHexString("FF00")];
        await Assert.That(Parquet.ReadDecimal(Field(precision), binaryType, values)).IsTrue();
        await Assert.That(values[0]).IsEqualTo(positiveBoundary);
        await Assert.That(values[1]).IsEqualTo(negativeBoundary);
        await Assert.That(static () => Parquet.ReadDecimal(Field(precision), 1, [new byte[] { 1 }])).Throws<FormatException>();
    }

    /// <summary>Constructs a legacy decimal annotation.</summary>
    /// <param name="precision">Declared precision.</param>
    /// <returns>The schema metadata.</returns>
    private static Dictionary<int, object> Field(int precision)
    {
        const int convertedField = 6;
        const int scaleField = 7;
        const int precisionField = 8;
        const int decimalType = 5;
        return new() { [convertedField] = decimalType, [scaleField] = Two, [precisionField] = precision };
    }
}
