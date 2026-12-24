// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Locks the first version of seeded SQL sampling to independent integer reference vectors.</summary>
public sealed class SamplingSequenceTests
{
    /// <summary>Checks binary inclusion boundaries without floating-point conversion.</summary>
    /// <param name="percentage">Decimal percentage.</param>
    /// <param name="expected">Unsigned scaled threshold.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("50", "170141183460469231731687303715884105728")]
    [Arguments("12.5", "42535295865117307932921825928971026432")]
    [Arguments("0.0000000000000000000000000001", "340282366")]
    [Arguments("99.99999999999999999999999999", "340282366920938463463374607397739974763")]
    [Arguments("33.333333333333333333333333333", "113427455640312821154458202476121795928")]
    public async Task BinaryThreshold(string percentage, string expected)
    {
        var threshold = SqlPercentage.Threshold(SqlPercentage.Parse(percentage));
        await Assert.That(threshold.ToString(CultureInfo.InvariantCulture)).IsEqualTo(expected);
    }

    /// <summary>Two percentages sharing the first 64 bits straddle the same second-word decision.</summary>
    /// <param name="suffix">Seeded sampling method.</param>
    /// <param name="expected">Expected inclusion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("74.15648787718234017187754477% (bernoulli, 42)", false)]
    [Arguments("74.15648787718234017187754478% (bernoulli, 42)", true)]
    [Arguments("74.15648787718234017187754477% (system, 42)", false)]
    [Arguments("74.15648787718234017187754478% (system, 42)", true)]
    public async Task SecondWord(string suffix, bool expected)
    {
        var rows = new Database().Current.QuerySql($"SELECT i FROM range(1) t(i) USING SAMPLE {suffix}", CancellationToken.None);
        await Assert.That(await rows.AnyAsync()).IsEqualTo(expected);
    }

    /// <summary>Checks repeatable stream membership and reservoir slot order for fixed inputs.</summary>
    /// <param name="suffix">Sampling syntax with a seed.</param>
    /// <param name="expected">Selected positions in enumeration order.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("USING SAMPLE 50% (bernoulli, 0)", "1,2,4,5,6,8,10")]
    [Arguments("TABLESAMPLE bernoulli(50%) REPEATABLE (42)", "1,2,3,4,6,8,10,11,15")]
    [Arguments("USING SAMPLE 50% (bernoulli, 9223372036854775807)", "0,3,4,5,6,11")]
    [Arguments("USING SAMPLE 4 ROWS (reservoir, 42)", "8,6,10,14")]
    [Arguments("USING SAMPLE 25% (reservoir, 42)", "11,3,5,7")]
    public async Task VersionOne(string suffix, string expected)
    {
        var rows = new Database().Current.QuerySql($"SELECT i FROM range(16) t(i) {suffix}", CancellationToken.None);
        var actual = await rows.Select(static row => (long)row["i"]!).ToArrayAsync();
        await Assert.That(string.Join(',', actual)).IsEqualTo(expected);
    }

    /// <summary>Seed 42 rejects the first block and keeps the second block and final singleton.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialSystemBlock()
    {
        const int block = 2048;
        const string sql = "SELECT i FROM range(4097) t(i) USING SAMPLE 50% (system, 42)";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var actual = await rows.Select(static row => (long)row["i"]!).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(block + 1);
        await Assert.That(actual[0]).IsEqualTo((long)block);
        await Assert.That(actual[^1]).IsEqualTo((long)block + block);
    }

    /// <summary>Checks every position across 1,024 seeds against independently computed inclusion counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InclusionByPosition()
    {
        const int population = 8;
        const int seeds = 1024;
        const int capacity = 2;
        const decimal percent = 25M;
        var threshold = SqlPercentage.Threshold(percent);
        var included = new int[population];
        var retained = new int[population];
        var sample = new List<int>(capacity);
        for (var seed = 0; seed < seeds; seed++)
        {
            var stream = new SqlSampleRandom(seed);
            var reservoir = new SqlSampleRandom(seed);
            sample.Clear();
            for (var i = 0; i < population; i++)
            {
                if (stream.Include(threshold))
                {
                    included[i]++;
                }

                if (i < capacity)
                {
                    sample.Add(i);
                }
                else
                {
                    reservoir.Replace(sample, i, i + 1);
                }
            }

            foreach (var position in sample)
            {
                retained[position]++;
            }
        }

        await Assert.That(string.Join(',', included)).IsEqualTo("255,237,226,219,252,249,265,250");
        await Assert.That(string.Join(',', retained)).IsEqualTo("278,278,257,243,243,243,257,249");
    }

    /// <summary>Equality with an exact one-word boundary rejects the draw without advancing twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactBoundary()
    {
        const int bits = 64;
        const long seed = 42;
        const ulong first = 13_679_457_532_755_275_413UL;
        var random = new SqlSampleRandom(seed);
        await Assert.That(random.Include((UInt128)first << bits)).IsFalse();
        await Assert.That(random.Include(UInt128.One << (bits + bits - 1))).IsTrue();
    }
}
