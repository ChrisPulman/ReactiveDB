// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed bit reductions through each list entry point.</summary>
public sealed class SqlBitReductionListTests
{
    /// <summary>Bitwise operations.</summary>
    private static readonly string[] Operations = ["bit_and", "bit_or", "bit_xor"];

    /// <summary>Aggregate function aliases.</summary>
    private static readonly string[] Aliases = ["list_aggregate", "list_aggr", "array_aggregate", "array_aggr"];

    /// <summary>Checks direct and named reductions over a partial final byte and null gaps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesAndNullGaps()
    {
        foreach (var operation in Operations)
        {
            var expected = BitString.Parse(operation switch
            {
                "bit_and" => "100000001",
                "bit_or" => "111111111",
                _ => "011111110",
            });
            const string values = "[NULL,CAST('101010101' AS BIT),NULL,CAST('110101011' AS BIT),NULL]";
            await GroupingAssertions.CheckAsync($"SELECT list_{operation}({values})", [[expected]]);
            foreach (var name in Aliases)
            {
                await GroupingAssertions.CheckAsync($"SELECT {name}({values}, '{operation}')", [[expected]]);
            }
        }
    }

    /// <summary>Checks missing lists, empty lists, null elements and singleton preservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndSingleton()
    {
        foreach (var operation in Operations)
        {
            await GroupingAssertions.CheckAsync(
                $"SELECT list_{operation}(NULL), list_{operation}([]), list_{operation}([NULL,NULL]), list_{operation}([NULL,CAST('00101' AS BIT),NULL])",
                [[null, null, null, BitString.Parse("00101")]]);
            foreach (var name in Aliases)
            {
                await GroupingAssertions.CheckAsync($"SELECT {name}(NULL,'{operation}'), {name}([],'{operation}'), {name}([NULL],'{operation}')", [[null, null, null]]);
            }
        }
    }

    /// <summary>Rejects incompatible lengths, mixed domains and extra arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidOperands()
    {
        var snapshot = new Database().Current;
        foreach (var operation in Operations)
        {
            foreach (var values in new[]
            {
                "[CAST('1' AS BIT),CAST('01' AS BIT)]",
                "[CAST('1' AS BIT),1]",
                "[1,CAST('1' AS BIT)]",
                "[CAST('1' AS BIT),'1']",
            })
            {
                await Assert.That(async () => await snapshot.QuerySql($"SELECT list_{operation}({values})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
                foreach (var name in Aliases)
                {
                    await Assert.That(async () => await snapshot.QuerySql($"SELECT {name}({values},'{operation}')", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
                }
            }

            await Assert.That(async () => await snapshot.QuerySql($"SELECT list_{operation}([CAST('1' AS BIT)],1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            await Assert.That(async () => await snapshot.QuerySql($"SELECT list_aggregate([CAST('1' AS BIT)],'{operation}',1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
