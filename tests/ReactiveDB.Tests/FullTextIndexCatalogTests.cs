// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises immutable index publication and retention.</summary>
public sealed class FullTextIndexCatalogTests
{
    /// <summary>Checks lifecycle, configuration changes and independent readers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Lifecycle()
    {
        const string Scope = "main.docs";
        const string Analyzer = "porter:v1";
        var source = new Database().Current;
        var empty = new FullTextIndexCatalog<string>();
        var created = empty.Create(Scope, source, Analyzer, static _ => "old");
        var retained = created.Get(Scope);
        var rebuilt = created.Rebuild(Scope, source, "porter:v2", static _ => "new");
        await Assert.That(empty.Count).IsEqualTo(0);
        await Assert.That(created.Count).IsEqualTo(1);
        await Assert.That(retained.Source).IsSameReferenceAs(source);
        await Assert.That(retained.AnalyzerIdentity).IsEqualTo(Analyzer);
        await Assert.That(retained.IsStale(source, Analyzer)).IsFalse();
        await Assert.That(retained.IsStale(source, "porter:v2")).IsTrue();
        await Assert.That(retained.IsStale(new Database().Current, Analyzer)).IsTrue();
        await Assert.That(rebuilt.Get(Scope).Payload).IsEqualTo("new");
        await Assert.That(rebuilt.Drop(Scope).Count).IsEqualTo(0);
        const int Readers = 20;
        var readers = new Task[Readers];
        for (var i = 0; i < Readers; i++)
        {
            readers[i] = Task.Run(async () => await Assert.That(retained.Payload).IsEqualTo("old"));
        }

        await Task.WhenAll(readers);
    }

    /// <summary>Checks invalid inputs and factory rollback.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Failures()
    {
        var source = new Database().Current;
        var catalog = new FullTextIndexCatalog<string>().Create("docs", source, "v1", static _ => "old");
        await Assert.That(() => catalog.Create("docs", source, "v1", static _ => "bad")).Throws<InvalidOperationException>();
        await Assert.That(() => catalog.Create("other", source, "v1", static _ => null!)).Throws<InvalidOperationException>();
        await Assert.That(() => catalog.Rebuild("docs", source, "v1", static _ => throw new InvalidOperationException())).Throws<InvalidOperationException>();
        await Assert.That(() => catalog.Get("missing")).Throws<KeyNotFoundException>();
        await Assert.That(() => catalog.Get(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Create(string.Empty, source, "v1", static _ => "x")).Throws<ArgumentException>();
        await Assert.That(() => catalog.Create("x", null!, "v1", static _ => "x")).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Create("x", source, string.Empty, static _ => "x")).Throws<ArgumentException>();
        await Assert.That(() => catalog.Create("x", source, "v1", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Get("docs").IsStale(null!, "v1")).Throws<ArgumentNullException>();
        await Assert.That(() => catalog.Get("docs").IsStale(source, string.Empty)).Throws<ArgumentException>();
        await Assert.That(catalog.Get("docs").Payload).IsEqualTo("old");
    }
}
