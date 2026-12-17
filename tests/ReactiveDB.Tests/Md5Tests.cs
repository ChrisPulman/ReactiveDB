// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Legacy digest SQL compatibility.</summary>
public sealed class Md5Tests
{
    /// <summary>Checks canonical vectors and exact unsigned numeric results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Vectors()
    {
        const ulong lower = 8_250_560_606_382_298_838UL;
        const ulong upper = 12_704_604_231_530_709_392UL;
        const string abc = "900150983cd24fb0d6963f7d28e17f72";
        const int multiBlockLength = 80;
        const int paddingBoundary = 56;
        await GroupingAssertions.CheckAsync(
            "SELECT md5(''), md5('abc'), md5(encode('abc')), md5(NULL), md5_number('abc'), md5_number_lower('abc'), md5_number_upper('abc')",
            [["d41d8cd98f00b204e9800998ecf8427e", abc, abc, null,
                UInt128.Parse("152195979970564155685860391459828531600", System.Globalization.CultureInfo.InvariantCulture), lower, upper]]);
        await GroupingAssertions.CheckAsync(
            "SELECT md5('é😀')=md5(encode('é😀')), md5_number('abc')=md5_number(encode('abc')), "
            + "md5_number_lower(NULL), md5_number_upper(NULL), md5_number(NULL)",
            [[true, true, null, null, null]]);
        var hash = SqlBlob.Bind<object>("MD5", [static row => row])!;
        await Assert.That(hash("abc"u8.ToArray())).IsEqualTo(abc);
        await GroupingAssertions.CheckAsync(
            "SELECT md5_number('message digest')",
            [[UInt128.Parse("276987977463264498852054856449487629305", System.Globalization.CultureInfo.InvariantCulture)]]);
        await Assert.That(hash(new string('a', multiBlockLength))).IsEqualTo("b15af9cdabbaea0516866a33d8fd0f98");
        await Assert.That(hash(new string('a', paddingBoundary))).IsEqualTo("3b0c8ac703f828b04c6c197006d17218");
        await GroupingAssertions.CheckAsync("SELECT md5_number_lower(encode('abc')), md5_number_upper(encode('abc'))", [[lower, upper]]);
    }

    /// <summary>Rejects invalid arity, invalid text and unsupported types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var name in new[] { "md5", "md5_number", "md5_number_lower", "md5_number_upper" })
        {
            foreach (var arguments in new[] { string.Empty, "'a', 'b'", "42" })
            {
                await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {name}({arguments})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
            }
        }

        var hash = SqlBlob.Bind<object>("MD5", [static row => row])!;
        await Assert.That(() => hash("\ud800")).Throws<System.Text.EncoderFallbackException>();
        await Assert.That(static () => SqlMd5.Hex(null!)).Throws<FormatException>();
    }
}
