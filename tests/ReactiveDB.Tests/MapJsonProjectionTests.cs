// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ordered map JSON projection tests.</summary>
public sealed class MapJsonProjectionTests
{
    /// <summary>Preserves ordered map properties and nested values.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected JSON.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("to_json(map())", "{}")]
    [Arguments("to_json(map([CAST('170141183460469231731687303715884105727' AS HUGEINT)],[1]))", "{\"170141183460469231731687303715884105727\":1}")]
    [Arguments("to_json(map([CAST('-170141183460469231731687303715884105728' AS HUGEINT)],[1]))", "{\"-170141183460469231731687303715884105728\":1}")]
    [Arguments("to_json(map(['b','a'],[2,1]))", "{\"b\":2,\"a\":1}")]
    [Arguments("to_json(map([2,1],[NULL,3]))", "{\"2\":null,\"1\":3}")]
    [Arguments("to_json(map([true,false],[1,2]))", "{\"true\":1,\"false\":2}")]
    [Arguments("json_array(map(['a'],[[1,2]]))", "[{\"a\":[1,2]}]")]
    public async Task Project(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsEqualTo(expected);
    }

    /// <summary>Rejects property collisions and unsupported keys.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("to_json(map([1,'1'],[1,2]))")]
    [Arguments("to_json(map([[1]],[2]))")]
    public async Task Reject(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression} AS result", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
