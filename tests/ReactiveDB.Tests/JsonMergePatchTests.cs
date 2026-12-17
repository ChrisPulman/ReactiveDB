// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Merge patch regression cases.</summary>
public sealed class JsonMergePatchTests
{
    /// <summary>Checks replacements, deletions and sequential patches.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Merges()
    {
        var cases = new (string Args, string? Expected)[]
        {
            ("'{\"a\":1,\"b\":2}', '{\"a\":null,\"c\":3}'", "{\"b\":2,\"c\":3}"),
            ("'{\"a\":{\"b\":1}}', '{\"a\":{\"c\":2}}'", "{\"a\":{\"b\":1,\"c\":2}}"),
            ("'[]','{\"x\":null,\"a\":1}','[2]'", "[2]"),
            ("'{}','null'", "null"),
            ("'null','{\"a\":1}'", "{\"a\":1}"),
            ("NULL,'{}'", null),
            ("'{}',NULL", null),
        };
        foreach (var item in cases)
        {
            var row = await new Database().Current.QuerySql($"SELECT json_merge_patch({item.Args})", CancellationToken.None).SingleAsync();
            foreach (var value in row.Values)
            {
                await Assert.That(value).IsEqualTo(item.Expected);
            }
        }
    }

    /// <summary>Rejects invalid arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalid()
    {
        foreach (var args in new[] { string.Empty, "'{}'", "1,'{}'", "'{','{}'" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT json_merge_patch({args})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
