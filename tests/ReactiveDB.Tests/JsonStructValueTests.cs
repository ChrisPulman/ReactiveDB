// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Read-only transformed struct contracts.</summary>
public sealed class JsonStructValueTests
{
    /// <summary>Recursive objects own read-only fields and preserve nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Immutable()
    {
        var row = await new Database().Current.QuerySql("SELECT json_transform('[{\"Name\":1}]', '[{\"Name\":\"INTEGER\",\"missing\":\"INTEGER\"}]') AS v", CancellationToken.None).SingleAsync();
        var list = (IReadOnlyList<object?>)row["v"]!;
        var fields = (IDictionary<string, object?>)list[0]!;
        await Assert.That(fields.IsReadOnly).IsTrue();
        await Assert.That(fields["name"]).IsEqualTo(1);
        await Assert.That(fields["missing"]).IsNull();
        await Assert.That(() => fields.Add("extra", 1)).Throws<NotSupportedException>();
    }

    /// <summary>Validates duplicate fields even beneath arrays.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Duplicate() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT json_transform('[]', '[{\"a\":\"INTEGER\",\"A\":\"INTEGER\"}]') AS v",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Compares transformed structs using SQL value semantics.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Equality()
    {
        var row = await new Database().Current.QuerySql("SELECT json_transform('{\"a\":1}', '{\"a\":\"INTEGER\"}') = struct_pack(a := 1) AS v", CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["v"]!).IsTrue();
    }
}
