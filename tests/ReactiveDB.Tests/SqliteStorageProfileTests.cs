// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO;

namespace ReactiveDB.Tests;

/// <summary>Checks lossless declarations inferred from physical SQLite storage values.</summary>
public sealed class SqliteStorageProfileTests
{
    /// <summary>First integer that a DOUBLE cannot represent exactly.</summary>
    private const long Inexact = 9_007_199_254_740_993L;

    /// <summary>Exactly representable integer beyond the consecutive DOUBLE integer range.</summary>
    private const long ExactLarge = 9_007_199_254_740_994L;

    /// <summary>Integer output declaration.</summary>
    private const string IntegerType = "BIGINT";

    /// <summary>Real output declaration.</summary>
    private const string RealType = "DOUBLE";

    /// <summary>Text output declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Binary output declaration.</summary>
    private const string BlobType = "BLOB";

    /// <summary>Sample text value.</summary>
    private const string TextValue = "text";

    /// <summary>Null-only profiles select the source affinity fallback.</summary>
    /// <param name="affinity">Declared affinity.</param>
    /// <param name="expected">Resulting declaration.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(SqliteAffinity.Integer, IntegerType)]
    [Arguments(SqliteAffinity.Numeric, RealType)]
    [Arguments(SqliteAffinity.Real, RealType)]
    [Arguments(SqliteAffinity.Text, TextType)]
    [Arguments(SqliteAffinity.Blob, BlobType)]
    [Arguments(SqliteAffinity.Any, BlobType)]
    [Arguments((SqliteAffinity)int.MaxValue, BlobType)]
    public async Task NullFallback(SqliteAffinity affinity, string expected)
    {
        SqliteStorageProfile profile = default;
        profile.Observe(null);
        await Assert.That(profile.Declaration(affinity)).IsEqualTo(expected);
    }

    /// <summary>Observed families override affinity and permit repeated values and nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ObservedFamilies()
    {
        (object Value, string Expected)[] cases = [(1L, IntegerType), (1D, RealType), (TextValue, TextType), (Array.Empty<byte>(), BlobType)];
        foreach (var (value, expected) in cases)
        {
            SqliteStorageProfile profile = default;
            profile.Observe(value);
            profile.Observe(null);
            profile.Observe(value);
            await Assert.That(profile.Declaration(SqliteAffinity.Any)).IsEqualTo(expected);
        }
    }

    /// <summary>Integer and real values combine only when every integer is exactly representable.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExactMixedNumericValues()
    {
        SqliteStorageProfile integerFirst = default;
        integerFirst.Observe(ExactLarge);
        integerFirst.Observe(1D);
        integerFirst.Observe(1L);
        await Assert.That(integerFirst.Declaration(SqliteAffinity.Integer)).IsEqualTo(RealType);

        SqliteStorageProfile realFirst = default;
        realFirst.Observe(1D);
        realFirst.Observe(ExactLarge);
        await Assert.That(realFirst.Declaration(SqliteAffinity.Text)).IsEqualTo(RealType);
    }

    /// <summary>Inexact integers remain valid alone but cannot share a real declaration in either order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InexactMixedNumericValues()
    {
        SqliteStorageProfile integerFirst = default;
        integerFirst.Observe(Inexact);
        integerFirst.Observe(long.MaxValue);
        await Assert.That(integerFirst.Declaration(SqliteAffinity.Real)).IsEqualTo(IntegerType);
        await Assert.That(() => integerFirst.Observe(1D)).Throws<InvalidDataException>();

        SqliteStorageProfile realFirst = default;
        realFirst.Observe(1D);
        await Assert.That(() => realFirst.Observe(Inexact)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unsupported CLR types and different nonnumeric physical families.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IncompatibleStorage()
    {
        object[] unsupported = [1, 1M, true, new object()];
        foreach (var value in unsupported)
        {
            SqliteStorageProfile profile = default;
            await Assert.That(() => profile.Observe(value)).Throws<InvalidDataException>();
        }

        (object First, object Second)[] pairs =
        [
            (1L, TextValue), (TextValue, 1L), (1D, Array.Empty<byte>()),
            (Array.Empty<byte>(), 1D), (TextValue, Array.Empty<byte>()), (Array.Empty<byte>(), TextValue)
        ];
        foreach (var (first, second) in pairs)
        {
            SqliteStorageProfile profile = default;
            profile.Observe(first);
            await Assert.That(() => profile.Observe(second)).Throws<InvalidDataException>();
        }
    }
}
