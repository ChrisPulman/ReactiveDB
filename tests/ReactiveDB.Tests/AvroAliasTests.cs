// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named and field aliases during Avro reader schema resolution.</summary>
public sealed class AvroAliasTests
{
    /// <summary>Writer record with a discarded array and reordered scalar fields.</summary>
    private const string Writer = """
        {"type":"record","name":"Legacy","namespace":"old.pkg","fields":[
          {"name":"unused","type":{"type":"array","items":"long"}},
          {"name":"old_amount","type":"int"},
          {"name":"keep","type":"string"}]}
        """;

    /// <summary>Amount written and widened from int to long.</summary>
    private const int Amount = 7;

    /// <summary>Number of selected reader fields.</summary>
    private const int FieldCount = 2;

    /// <summary>Discarded writer field name.</summary>
    private const string Unused = "unused";

    /// <summary>Writer field name selected by an alias.</summary>
    private const string OldAmount = "old_amount";

    /// <summary>Unchanged field name.</summary>
    private const string Keep = "keep";

    /// <summary>Sample unchanged field value.</summary>
    private const string Hello = "hello";

    /// <summary>Resolves qualified and relative record aliases and reader field aliases.</summary>
    /// <param name="readerNamespace">Namespace of the reader record.</param>
    /// <param name="alias">Alias identifying the writer record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("old.pkg", "Legacy")]
    [Arguments("new.pkg", "old.pkg.Legacy")]
    public async Task ReaderAliasesReorderAndDiscard(string readerNamespace, string alias)
    {
        var row = new Dictionary<string, object?> { [Unused] = new object?[] { 1L, 0L }, [OldAmount] = Amount, [Keep] = Hello };
        var result = await AvroResolutionFixture.ResolveAsync(Writer, Reader(readerNamespace, alias), row);
        await Assert.That(result.Count).IsEqualTo(FieldCount);
        await Assert.That(string.Join(",", result.Keys)).IsEqualTo("keep,amount");
        await Assert.That(result[Keep]).IsEqualTo(Hello);
        await Assert.That(result["amount"]).IsEqualTo((long)Amount);
        await Assert.That(result.ContainsKey(Unused)).IsFalse();
        await Assert.That(result.ContainsKey(OldAmount)).IsFalse();
    }

    /// <summary>Qualifies relative aliases in the reader namespace rather than the writer namespace.</summary>
    /// <param name="readerNamespace">Namespace of the reader record.</param>
    /// <param name="alias">Alias that does not identify the writer record.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("new.pkg", "Legacy")]
    [Arguments("old.pkg", "Wrong")]
    [Arguments("new.pkg", "other.pkg.Legacy")]
    public async Task NonmatchingAliasesAreRejected(string readerNamespace, string alias)
    {
        var row = new Dictionary<string, object?> { [Unused] = Array.Empty<object?>(), [OldAmount] = Amount, [Keep] = Hello };
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(Writer, Reader(readerNamespace, alias), row)).Throws<InvalidDataException>();
    }

    /// <summary>Applies named and field aliases inside a nested record.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedAliases()
    {
        const string writer = """{"type":"record","name":"Old","namespace":"origin","fields":[{"name":"ignored","type":"int"},{"name":"old_name","type":"string"}]}""";
        const string reader = """{"type":"record","name":"New","namespace":"destination","aliases":["origin.Old"],"fields":[{"name":"name","type":"string","aliases":["old_name"]}]}""";
        var value = new Dictionary<string, object?> { ["ignored"] = Amount, ["old_name"] = "nested" };
        var resolved = await AvroResolutionFixture.ValueAsync(writer, reader, value);
        var nested = (IReadOnlyDictionary<string, object?>)resolved!;
        await Assert.That(nested.Count).IsEqualTo(1);
        await Assert.That(nested["name"]).IsEqualTo("nested");
        await Assert.That(nested.ContainsKey("ignored")).IsFalse();
    }

    /// <summary>Builds a reader record with the specified namespace and alias.</summary>
    /// <param name="readerNamespace">Namespace of the reader record.</param>
    /// <param name="alias">Reader record alias.</param>
    /// <returns>Reader schema JSON.</returns>
    private static string Reader(string readerNamespace, string alias) => $$"""
        {"type":"record","name":"Current","namespace":"{{readerNamespace}}","aliases":["{{alias}}"],"fields":[
          {"name":"keep","type":"string"},
          {"name":"amount","type":"long","aliases":["old_amount"]}]}
        """;
}
