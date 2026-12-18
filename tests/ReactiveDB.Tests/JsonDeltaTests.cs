// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>JSON delta compatibility cases.</summary>
public sealed class JsonDeltaTests
{
    /// <summary>Verifies recursive merging and differences.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Evaluates()
    {
        const string NullMember = "{\"a\":null}";
        var cases = new (string Sql, string? Expected)[]
        {
            ("json_deep_merge('{\"a\":1}','{\"a\":null,\"b\":2}')", "{\"a\":1,\"b\":2}"),
            ("json_deep_merge(NULL,'{\"a\":1}')", "{\"a\":1}"),
            ("json_deep_merge('{}',NULL)", null),
            ("json_deep_merge('{}','null')", "{}"),
            ("json_deep_merge('[]','{\"a\":{\"b\":1}}','{\"a\":{\"c\":[null,2]}}')", "{\"a\":{\"b\":1,\"c\":[null,2]}}"),
            ("json_merge_patch_diff('{\"a\":1,\"b\":2}','{\"a\":1,\"c\":3}')", "{\"b\":null,\"c\":3}"),
            ("json_merge_patch_diff('{\"a\":{\"x\":1}}','{\"a\":{\"x\":2}}')", "{\"a\":{\"x\":2}}"),
            ("json_merge_patch_diff('[]','[9007199254740993]')", "[9007199254740993]"),
            ("json_merge_patch_diff('{}','{}')", "{}"),
            ("json_merge_patch_diff(NULL,'{}')", "{}"),
            ("json_merge_patch_diff('{}','null')", "null"),
            ("json_merge_patch_diff('1','{\"a\":null}')", NullMember),
            ("json_deep_merge('{\"a\":1}',NULL,'{\"b\":2}')", "{\"b\":2}"),
            ("json_deep_merge('42','{\"a\":null}')", NullMember),
            ("json_deep_merge('{\"a\":1}','{\"a\":{\"b\":null},\"c\":null}')", "{\"a\":{\"b\":null}}"),
            ("json_deep_merge('42','null')", "42"),
            ("json_deep_merge('null','null')", "null"),
            ("json_deep_merge('1','true')", "true"),
            ("json_deep_merge('{\"a\":null}','{\"a\":null}')", NullMember),
            ("json_deep_merge(NULL,NULL)", null),
            ("json_merge_patch_diff('{}',NULL)", null),
        };
        foreach (var item in cases)
        {
            var row = await new Database().Current.QuerySql($"SELECT {item.Sql} AS result", CancellationToken.None).SingleAsync();
            await Assert.That(row["result"]).IsEqualTo(item.Expected);
        }
    }

    /// <summary>Rejects invalid input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalid()
    {
        foreach (var expression in new[] { "json_deep_merge('{}')", "json_merge_patch_diff('{}','{}','{}')", "json_deep_merge(1,'{}')", "json_deep_merge('{','{}')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
