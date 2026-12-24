// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lane membership against an independent scalar nullable-key reference.</summary>
public sealed class IntegerSetLaneDifferentialTests
{
    /// <summary>Number of deterministic nullable-key layouts.</summary>
    private const int ScenarioCount = 12;

    /// <summary>Number of input encounters in each layout.</summary>
    private const int RowCount = 192;

    /// <summary>Number of recurring logical keys.</summary>
    private const int IdentityCount = 17;

    /// <summary>Period controlling nullable components.</summary>
    private const int NullPeriod = 5;

    /// <summary>Stride separating neighboring component values.</summary>
    private const int ComponentStride = 31;

    /// <summary>Width covering the first specialized lane.</summary>
    private const int SingleWidth = 1;

    /// <summary>Width covering the second specialized lane.</summary>
    private const int PairWidth = 2;

    /// <summary>Width covering the third specialized lane.</summary>
    private const int TripleWidth = 3;

    /// <summary>Width covering the first general lane.</summary>
    private const int GeneralWidth = 4;

    /// <summary>Width immediately below a validity-word boundary.</summary>
    private const int BelowWordWidth = 63;

    /// <summary>Width at a validity-word boundary.</summary>
    private const int WordWidth = 64;

    /// <summary>Width immediately above a validity-word boundary.</summary>
    private const int AboveWordWidth = 65;

    /// <summary>Width crossing two validity-word boundaries.</summary>
    private const int MultipleWordWidth = 129;

    /// <summary>Verifies first encounters while repeatedly overwriting the reusable candidate buffer.</summary>
    /// <returns>The asynchronous assertion completion.</returns>
    [Test]
    public async Task DeterministicNullableKeysMatchScalarReference()
    {
        int[] widths = [SingleWidth, PairWidth, TripleWidth, GeneralWidth, BelowWordWidth, WordWidth, AboveWordWidth, MultipleWordWidth];
        foreach (var width in widths)
        {
            for (var scenario = 0; scenario < ScenarioCount; scenario++)
            {
                var lanes = new SqlIntegerSetLanes(width);
                var accepted = new List<(bool Valid, long Bits)[]>();
                var buffer = lanes.Key;
                for (var row = 0; row < RowCount; row++)
                {
                    Fill(buffer, scenario, row);
                    var expected = AcceptScalar(accepted, buffer);
                    await Assert.That(lanes.Accept()).IsEqualTo(expected);
                    await Assert.That(ReferenceEquals(lanes.Key, buffer)).IsTrue();
                }
            }
        }
    }

    /// <summary>Fills a recurring logical key with varying ignored null payloads.</summary>
    /// <param name="key">The reusable candidate storage.</param>
    /// <param name="scenario">The deterministic layout.</param>
    /// <param name="row">The encounter index.</param>
    private static void Fill((bool Valid, long Bits)[] key, int scenario, int row)
    {
        var identity = row % IdentityCount;
        for (var column = 0; column < key.Length; column++)
        {
            var valid = (identity + column + scenario) % NullPeriod != 0;
            var bits = identity switch
            {
                0 => long.MinValue,
                1 => long.MaxValue,
                _ => ((long)identity * ComponentStride) - column - scenario,
            };
            key[column] = (valid, valid ? bits : ((long)row * ComponentStride) + column);
        }
    }

    /// <summary>Performs a scalar linear search and owns snapshots of new logical keys.</summary>
    /// <param name="accepted">Previously accepted scalar snapshots.</param>
    /// <param name="candidate">The candidate nullable key.</param>
    /// <returns>Whether this is the first encounter of the logical key.</returns>
    private static bool AcceptScalar(List<(bool Valid, long Bits)[]> accepted, (bool Valid, long Bits)[] candidate)
    {
        foreach (var previous in accepted)
        {
            var equal = true;
            for (var column = 0; column < candidate.Length; column++)
            {
                if (previous[column].Valid == candidate[column].Valid
                    && (!candidate[column].Valid || previous[column].Bits == candidate[column].Bits))
                {
                    continue;
                }

                equal = false;
                break;
            }

            if (equal)
            {
                return false;
            }
        }

        var snapshot = new (bool Valid, long Bits)[candidate.Length];
        for (var column = 0; column < candidate.Length; column++)
        {
            snapshot[column] = candidate[column];
        }

        accepted.Add(snapshot);
        return true;
    }
}
