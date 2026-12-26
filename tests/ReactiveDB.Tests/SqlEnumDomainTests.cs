// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests immutable SQL enum declarations.</summary>
public sealed class SqlEnumDomainTests
{
    /// <summary>Checks declaration codes and typed open ranges.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const int labelCount = 3;
        var labels = new[] { "sad", "ok", "happy" };
        var domain = new SqlEnumDomain("db", "main", "mood", labels);
        labels[0] = "changed";
        await Assert.That(domain.Catalog).IsEqualTo("db");
        await Assert.That(domain.Schema).IsEqualTo("main");
        await Assert.That(domain.Name).IsEqualTo("mood");
        await Assert.That(domain.Labels[0]).IsEqualTo("sad");
        var value = domain.CreateValue("ok");
        await Assert.That(value.Domain).IsEqualTo(domain);
        await Assert.That(value.Label).IsEqualTo("ok");
        await Assert.That(value.Code).IsEqualTo(1);
        await Assert.That(value.ToString()).IsEqualTo("ok");
        await Assert.That(domain.CreateValue(null).ToString()).IsEmpty();
        await Assert.That(domain.CreateValue(null).Label).IsNull();
        await Assert.That(domain.Range(domain.CreateValue(null), domain.CreateValue(null)).Count).IsEqualTo(labelCount);
        await Assert.That(domain.Range(value, value)[0]).IsEqualTo("ok");
        await Assert.That(domain.Range(domain.CreateValue("happy"), domain.CreateValue("sad")).Count).IsEqualTo(0);
        await Assert.That(() => domain.CreateValue("OK")).Throws<ArgumentException>();
        await Assert.That(() => domain.Range(null!, value)).Throws<ArgumentNullException>();
        await Assert.That(() => domain.Range(value, null!)).Throws<ArgumentNullException>();
        foreach (var other in new[]
        {
            new SqlEnumDomain("different-catalog", "main", "mood", ["sad"]),
            new SqlEnumDomain("db", "different-schema", "mood", ["sad"]),
            new SqlEnumDomain("db", "main", "different-name", ["sad"]),
            new SqlEnumDomain("db", "main", "mood", ["sad"]),
        })
        {
            await Assert.That(() => domain.Range(value, other.CreateValue(null))).Throws<ArgumentException>();
        }

        await Assert.That(static () => new SqlEnumDomain(null!, "main", "mood", ["a"])).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlEnumDomain("db", null!, "mood", ["a"])).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlEnumDomain("db", "main", null!, ["a"])).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlEnumDomain("db", "main", "mood", null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new SqlEnumDomain("db", "main", "mood", [])).Throws<ArgumentException>();
        await Assert.That(static () => new SqlEnumDomain("db", "main", "mood", ["a", "a"])).Throws<ArgumentException>();
        await Assert.That(static () => new SqlEnumDomain("db", "main", "mood", [null!])).Throws<ArgumentNullException>();
    }
}
