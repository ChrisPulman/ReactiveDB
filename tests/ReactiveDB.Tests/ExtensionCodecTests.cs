// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the public codec, value, registration and exception contracts.</summary>
public sealed class ExtensionCodecTests
{
    /// <summary>Newer payload version.</summary>
    private const int Newer = 2;

    /// <summary>Sample amount.</summary>
    private const int Amount = 5;

    /// <summary>SQL type used by most cases.</summary>
    private const string Money = "app_money";

    /// <summary>Accepts names in the reserved namespace and stores them in lowercase.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidNameIsLowercase()
    {
        const int version = 3;
        var codec = new CodecMoneyCodec(version, "APP_Money_2");
        await Assert.That(codec.Name).IsEqualTo("app_money_2");
        await Assert.That(codec.Version).IsEqualTo(version);
    }

    /// <summary>Rejects names outside the reserved namespace.</summary>
    /// <param name="name">Invalid name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("money")]
    [Arguments("app_")]
    [Arguments("app_a-b")]
    [Arguments("app_\u00e9")]
    public async Task InvalidNameIsRejected(string name) => await Assert.That(() => new CodecMoneyCodec(1, name)).Throws<ArgumentException>();

    /// <summary>Rejects versions that are not positive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidVersionIsRejected() => await Assert.That(static () => new CodecMoneyCodec(0)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Compares values by codec name and encoded content, not by codec instance or stored version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualityUsesNameAndCurrentEncoding()
    {
        var amount = new CodecMoney(Amount, "EUR");
        var first = new CodecMoneyCodec().CreateValue(amount);
        var second = new CodecMoneyCodec().CreateValue(amount);
        await Assert.That(first.CodecName).IsEqualTo(Money);
        await Assert.That(first.Version).IsEqualTo(1);
        await Assert.That(first.Value).IsEqualTo(amount);
        await Assert.That(first.ToString()).IsEqualTo("EUR 5");
        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals((object)new CodecMoneyCodec(1, "app_other").CreateValue(amount))).IsFalse();
        await Assert.That(first.Equals(new CodecMoneyCodec().CreateValue(new(Amount + 1, "EUR")))).IsFalse();
        await Assert.That(first.Equals("EUR 5")).IsFalse();
    }

    /// <summary>Rejects null values and payloads, and comparisons between types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidValuesAreRejected()
    {
        await Assert.That(static () => new CodecMoneyCodec().CreateValue(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new CodecNullCodec().CreateValue(string.Empty)).Throws<InvalidOperationException>();
        var left = new CodecMoneyCodec().CreateValue(new(1, "EUR"));
        var right = new CodecNullCodec().CreateValue("x");
        await Assert.That(() => left.CompareTo(right)).Throws<InvalidOperationException>();
        await Assert.That(() => SqlComparison.Compare(left, "EUR 1")).Throws<InvalidOperationException>();
        await Assert.That(static () => SqlComparison.Compare(WktGeometry.Parse("POINT EMPTY", CancellationToken.None), "POINT EMPTY")).Throws<InvalidOperationException>();
    }

    /// <summary>Orders values by their encoded bytes when the codec defines no order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultOrderUsesEncodedBytes()
    {
        var codec = new CodecNullCodec();
        await Assert.That(codec.CreateValue("z").CompareTo(codec.CreateValue("aa"))).IsNegative();
        await Assert.That(codec.CreateValue("z").CompareTo(codec.CreateValue("a"))).IsEqualTo(0);
    }

    /// <summary>Reports null decoder results as corrupt content but keeps cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDecoderResultsAreRejected()
    {
        var error = await Assert.That(static () => new CodecNullCodec().Restore(1, [1])).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains("app_null");
        await Assert.That(static () => new CodecNullCodec(true).Restore(1, [1])).Throws<OperationCanceledException>();
    }

    /// <summary>Requires one codec per name and leaves the original schema unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RegistrationRejectsNullAndDuplicates()
    {
        var original = new DatabaseSchema();
        var schema = original.RegisterCodec(new CodecMoneyCodec());
        await Assert.That(schema).IsNotSameReferenceAs(original);
        await Assert.That(() => schema.RegisterCodec(new CodecMoneyCodec(Newer, "APP_MONEY"))).Throws<ArgumentException>();
        await Assert.That(() => schema.RegisterCodec(null!)).Throws<ArgumentNullException>();
        await Assert.That(original.RegisterCodec(new CodecMoneyCodec(Newer))).IsNotNull();
    }

    /// <summary>Describes the codec, stored version and registered version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExceptionNamesCodecAndVersions()
    {
        const int stored = 3;
        var older = new ExtensionCodecUnavailableException(Money, stored, Newer);
        await Assert.That(older.CodecName).IsEqualTo(Money);
        await Assert.That(older.StoredVersion).IsEqualTo(stored);
        await Assert.That(older.RegisteredVersion).IsEqualTo(Newer);
        await Assert.That(older.Message).IsEqualTo("The value needs codec 'app_money' version 3, but version 2 is registered.");
        await Assert.That(new ExtensionCodecUnavailableException(Money, null, null).Message)
            .IsEqualTo("The value needs codec 'app_money', which is not registered.");
        await Assert.That(new ExtensionCodecUnavailableException().CodecName).IsNull();
        await Assert.That(new ExtensionCodecUnavailableException("text").Message).IsEqualTo("text");
        await Assert.That(new ExtensionCodecUnavailableException("text", older).InnerException).IsSameReferenceAs(older);
    }

    /// <summary>Allows declarations from stored text only while reading it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StoredDeclarationsAreAcceptedOnlyDuringRecovery()
    {
        var connection = new SqlConnectionRandom();
        await Assert.That(connection.Session.Limits).IsNull();
        await Assert.That(connection.Types).IsNull();
        await Assert.That(SqlExtensionTypes.Recovering).IsFalse();
        await Assert.That(static () => new SqlLayout("v app_money")).Throws<FormatException>();
        using var scope = new SqlExtensionTypes(SqlExtensionTypes.None).Enter();
        var layout = new SqlLayout("v app_money PRIMARY KEY");
        await Assert.That(layout.Columns[0].Coded).IsTrue();
    }
}
