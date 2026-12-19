// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Exercises the public exact 38-digit decimal value.</summary>
public sealed class ExactDecimalTests
{
    /// <summary>Largest 38-digit coefficient.</summary>
    private const string Widest = "99999999999999999999999999999999999999";

    /// <summary>Smallest coefficient magnitude with 39 digits.</summary>
    private const string Overflow = "100000000000000000000000000000000000000";

    /// <summary>Checks the components, precision and invariant text.</summary>
    /// <param name="coefficient">Invariant coefficient text.</param>
    /// <param name="scale">Fractional digits.</param>
    /// <param name="precision">Expected precision.</param>
    /// <param name="text">Expected exact text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("12345", 2, 5, "123.45")]
    [Arguments("1", 3, 3, "0.001")]
    [Arguments("-5", 0, 1, "-5")]
    [Arguments("0", 0, 1, "0")]
    [Arguments("0", 38, 38, "0.00000000000000000000000000000000000000")]
    [Arguments($"-{Widest}", 38, 38, $"-0.{Widest}")]
    [Arguments(Widest, 0, 38, Widest)]
    public async Task Components(string coefficient, int scale, int precision, string text)
    {
        var value = new ExactDecimal(Int128.Parse(coefficient, CultureInfo.InvariantCulture), scale);
        await Assert.That(value.Coefficient.ToString(CultureInfo.InvariantCulture)).IsEqualTo(coefficient);
        await Assert.That(value.Scale).IsEqualTo(scale);
        await Assert.That(value.Precision).IsEqualTo(precision);
        await Assert.That(value.ToString()).IsEqualTo(text);
        await Assert.That(ExactDecimal.Parse(text)).IsEqualTo(value);
    }

    /// <summary>Checks the default value and maximum precision.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task DefaultIsZero()
    {
        const int maximum = 38;
        await Assert.That(ExactDecimal.MaximumPrecision).IsEqualTo(maximum);
        await Assert.That(default(ExactDecimal).ToString()).IsEqualTo("0");
        await Assert.That(default(ExactDecimal).Precision).IsEqualTo(1);
    }

    /// <summary>Rejects out-of-range scales and coefficients.</summary>
    /// <param name="coefficient">Invariant coefficient text.</param>
    /// <param name="scale">Fractional digits.</param>
    /// <param name="parameter">Expected parameter name.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("1", -1, "scale")]
    [Arguments("1", 39, "scale")]
    [Arguments(Overflow, 0, "coefficient")]
    [Arguments($"-{Overflow}", 2, "coefficient")]
    public async Task RejectsOutOfRange(string coefficient, int scale, string parameter)
    {
        var integer = Int128.Parse(coefficient, CultureInfo.InvariantCulture);
        var error = await Assert.That(() => new ExactDecimal(integer, scale)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(error!.ParamName).IsEqualTo(parameter);
    }

    /// <summary>Parses invariant text exactly.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="expected">Expected exact text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("-12.50", "-12.50")]
    [Arguments("+1", "1")]
    [Arguments(" 7 ", "7")]
    [Arguments(".5", "0.5")]
    [Arguments("1.25E3", "1250")]
    [Arguments("1.50e-1", "0.150")]
    [Arguments("0e100", "0")]
    [Arguments("0e-38", "0.00000000000000000000000000000000000000")]
    [Arguments("1e37", "10000000000000000000000000000000000000")]
    [Arguments($"-{Widest}e-38", $"-0.{Widest}")]
    public async Task Parses(string text, string expected)
    {
        await Assert.That(ExactDecimal.TryParse(text, out var parsed)).IsTrue();
        await Assert.That(parsed.ToString()).IsEqualTo(expected);
        await Assert.That(ExactDecimal.Parse(text)).IsEqualTo(parsed);
    }

    /// <summary>Rejects invalid text and values beyond 38 digits or scale 38.</summary>
    /// <param name="text">Input text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("abc")]
    [Arguments("1e")]
    [Arguments("1,5")]
    [Arguments(Overflow)]
    [Arguments("1e38")]
    [Arguments("1e39")]
    [Arguments("1e-39")]
    [Arguments("1e99999999999")]
    public async Task RejectsText(string? text)
    {
        await Assert.That(ExactDecimal.TryParse(text, out var parsed)).IsFalse();
        await Assert.That(parsed).IsEqualTo(default(ExactDecimal));
        if (text is null)
        {
            await Assert.That(static () => ExactDecimal.Parse(null!)).Throws<ArgumentNullException>();
        }
        else
        {
            await Assert.That(() => ExactDecimal.Parse(text)).Throws<FormatException>();
        }
    }

    /// <summary>Converts CLR decimals without changing digits or scale.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task FromClrDecimal()
    {
        const decimal amount = -1.20M;
        const int cents = 2;
        const int coefficient = -120;
        var exact = (ExactDecimal)amount;
        await Assert.That(exact).IsEqualTo(ExactDecimal.Parse("-1.20"));
        await Assert.That(ExactDecimal.FromDecimal(amount)).IsEqualTo(exact);
        await Assert.That(((ExactDecimal)decimal.MaxValue).ToString()).IsEqualTo(decimal.MaxValue.ToString(CultureInfo.InvariantCulture));
        await Assert.That(((ExactDecimal)decimal.MinValue).ToString()).IsEqualTo(decimal.MinValue.ToString(CultureInfo.InvariantCulture));
        await Assert.That((decimal)exact).IsEqualTo(amount);
        await Assert.That(exact.ToDecimal().Scale).IsEqualTo((byte)cents);
        await Assert.That(exact.Coefficient).IsEqualTo((Int128)coefficient);
    }

    /// <summary>Converts to CLR decimal when exact and drops only trailing fractional zeros.</summary>
    /// <param name="text">Exact input text.</param>
    /// <param name="expected">Expected invariant decimal text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments("1.000000000000000000000000000000", "1.0000000000000000000000000000")]
    [Arguments("79228162514264337593543950335.0", "79228162514264337593543950335")]
    [Arguments("-0.0000000000000000000000000000000000000", "0.0000000000000000000000000000")]
    [Arguments("0.0000000000000000000000000001", "0.0000000000000000000000000001")]
    public async Task ToClrDecimal(string text, string expected)
    {
        var value = ExactDecimal.Parse(text);
        await Assert.That(((decimal)value).ToString(CultureInfo.InvariantCulture)).IsEqualTo(expected);
        await Assert.That(value.ToDecimal()).IsEqualTo((decimal)value);
    }

    /// <summary>Throws when no CLR decimal holds the value exactly.</summary>
    /// <param name="text">Exact input text.</param>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    [Arguments(Widest)]
    [Arguments("79228162514264337593543950336")]
    [Arguments("0.00000000000000000000000000001")]
    [Arguments("1.00000000000000000000000000001")]
    public async Task ToClrDecimalOverflows(string text)
    {
        var value = ExactDecimal.Parse(text);
        await Assert.That(() => (decimal)value).Throws<OverflowException>();
        await Assert.That(value.ToDecimal).Throws<OverflowException>();
    }

    /// <summary>Compares coefficient and scale for equality.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task EqualityIncludesScale()
    {
        var tenths = ExactDecimal.Parse("1.0");
        const int ten = 10;
        var same = new ExactDecimal(ten, 1);
        await Assert.That(tenths == same).IsTrue();
        await Assert.That(tenths.GetHashCode()).IsEqualTo(same.GetHashCode());
        await Assert.That(tenths != ExactDecimal.Parse("1")).IsTrue();
        await Assert.That(tenths.Equals((object)same)).IsTrue();
    }

    /// <summary>Returns the public type from queries and accepts it as a parameter and stored value.</summary>
    /// <returns>Asynchronous assertion completion.</returns>
    [Test]
    public async Task QueriesReadAndWriteExactValues()
    {
        var token = CancellationToken.None;
        var database = new Database();
        var cast = await database.Current.QuerySql($"SELECT CAST('{Widest}' AS DECIMAL(38,0)) AS v", token).SingleAsync();
        await Assert.That(cast["v"]).IsEqualTo(ExactDecimal.Parse(Widest));
        var input = ExactDecimal.Parse("123456789012345678901234567890123456.7");
        var bound = await SqlParameters.Prepare("SELECT ? + 0.1 AS v").Bind(input).Query(database.Current, token).SingleAsync();
        await Assert.That(bound["v"]).IsEqualTo(ExactDecimal.Parse("123456789012345678901234567890123456.8"));
        var documented = await SqlParameters.Prepare("SELECT ? + 0.001 AS total").Bind(ExactDecimal.Parse("12345678901234567890123456789012345.678")).Query(database.Current, token).SingleAsync();
        await Assert.That(documented["total"]).IsEqualTo(ExactDecimal.Parse("12345678901234567890123456789012345.679"));
        await database.ExecuteSqlAsync("CREATE TABLE amounts (v DECIMAL(38,2))", token);
        await SqlParameters.Prepare("INSERT INTO amounts VALUES (?)").Bind(input).ExecuteAsync(database, token);
        var stored = await database.Current.QuerySql("SELECT v FROM amounts", token).SingleAsync();
        await Assert.That(stored["v"]).IsEqualTo(ExactDecimal.Parse("123456789012345678901234567890123456.70"));
    }
}
