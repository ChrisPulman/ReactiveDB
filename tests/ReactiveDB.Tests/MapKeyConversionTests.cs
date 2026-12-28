// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the conversion of lookup keys to the key type of a map.</summary>
public sealed class MapKeyConversionTests
{
    /// <summary>A key of another type finds the entry that equals it after conversion.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Result cells.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP {1: 'a'}['1'] AS a, MAP {'1': 'a'}[1] AS b, MAP {1.5: 'a'}['1.5'] AS c", "a,a,a")]
    [Arguments("MAP {DATE '2020-01-01': 'a'}['2020-01-01'] AS a, MAP {true: 'a'}['true'] AS b", "a,a")]
    [Arguments("MAP {1: 'a'}[1.0] AS a, MAP {1: 'a'}[1.5] AS b, MAP {1: 'a'}[99999999999] AS c", "a,NULL,NULL")]
    [Arguments("MAP {0.1::FLOAT: 'a'}[0.1] AS a, MAP {0.1::DOUBLE: 'a'}[0.1] AS b", "a,a")]
    [Arguments("MAP {1: 'a'}[NULL] AS a, MAP {}[1] AS b, MAP {1: 'a'}['2'] AS c", "NULL,NULL,NULL")]
    [Arguments("map_extract(MAP {1: 'a'}, '1') AS a, element_at(MAP {1: 'a'}, '1') AS b, map_contains(MAP {1: 'a'}, '1') AS c", "[a],[a],True")]
    [Arguments("map_contains_entry(MAP {1: 'a'}, '1', 'a') AS a, map_contains_entry(MAP {1: 'a'}, '2', 'a') AS b", "True,False")]
    [Arguments("MAP {[1, 2]: 'a'}[[1, 2]] AS a, MAP {[1, 2]: 'a'}['x'] AS b", "a,NULL")]
    public async Task KeysConvert(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>A key without a value of the key type is an error.</summary>
    /// <param name="expression">SQL expressions.</param>
    /// <param name="expected">Part of the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("MAP {1: 'a'}['x']", "A map lookup key cannot be converted to the key type INTEGER.")]
    [Arguments("map_contains(MAP {DATE '2020-01-01': 1}, 'no date')", "key type DATE")]
    [Arguments("map_extract(MAP {true: 1}, 'maybe')", "key type BOOLEAN")]
    public async Task UnconvertibleKeysFail(string expression, string expected)
    {
        var error = await Assert.That(async () => await QueryAnswers.ReadAsync($"SELECT {expression}")).Throws<FormatException>();
        await Assert.That(error!.Message).Contains(expected);
    }
}
