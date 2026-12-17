// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON containment query checks.</summary>
public sealed class JsonContainsTests
{
    /// <summary>Checks structural subset and recursive search.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Containment() => GroupingAssertions.CheckAsync(
        "SELECT json_contains('{\"a\":[1,2],\"b\":true}', '{\"a\":[2]}'), "
        + "json_contains('[1,{\"x\":null}]','null'), "
        + "json_contains('[1]','2'), "
        + "json_contains('true','true'), "
        + "json_contains('false','true'), "
        + "json_contains('1','1.0'), "
        + "json_contains('[]','[]'), "
        + "json_contains('{}','{\"x\":1}'), "
        + "json_contains(NULL,'1'), "
        + "json_contains('1',NULL)",
        [[true, true, false, true, false, true, true, false, null, null]]);

    /// <summary>Checks missing array members.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Missing() => GroupingAssertions.CheckAsync("SELECT json_contains('[1]','[2]'), json_contains('[2,1]','[1]')", [[false, true]]);

    /// <summary>Rejects invalid operands.</summary>
    /// <param name="expression">Expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("json_contains()")]
    [Arguments("json_contains('1')")]
    [Arguments("json_contains('1','1','1')")]
    public async Task Invalid(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
