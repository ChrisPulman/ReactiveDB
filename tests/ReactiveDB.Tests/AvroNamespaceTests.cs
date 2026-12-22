// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Round trips named schemas across Avro namespaces.</summary>
public sealed class AvroNamespaceTests
{
    /// <summary>First record field.</summary>
    private const string First = "first";

    /// <summary>Second record field.</summary>
    private const string Second = "second";

    /// <summary>Nullable record field.</summary>
    private const string Optional = "optional";

    /// <summary>Sample string value.</summary>
    private const string Three = "three";

    /// <summary>Nested record value field.</summary>
    private const string ValueName = "value";

    /// <summary>Number of records in a pair.</summary>
    private const int PairCount = 2;

    /// <summary>First sample numeric value.</summary>
    private const int FirstNumber = 42;

    /// <summary>Second sample numeric value.</summary>
    private const int SecondNumber = 73;

    /// <summary>Resolves an inherited namespace and reuses a declared record by its short name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InheritsNamespaceAndReusesShortName()
    {
        const string schema = """
            {"type":"record","name":"Root","namespace":"example.records","fields":[
              {"name":"first","type":{"type":"record","name":"Item","fields":[{"name":"value","type":"string"}]}},
              {"name":"second","type":"Item"},
              {"name":"optional","type":["null","Item"]}
            ]}
            """;
        var rows = await RoundTrip(
            schema,
            new Dictionary<string, object?> { [First] = Item("one"), [Second] = Item("two"), [Optional] = Item(Three) },
            new Dictionary<string, object?> { [First] = Item("four"), [Second] = Item("five"), [Optional] = null });

        await Assert.That(rows.Length).IsEqualTo(PairCount);
        await Assert.That(Value(rows[0], First)).IsEqualTo("one");
        await Assert.That(Value(rows[0], Second)).IsEqualTo("two");
        await Assert.That(Value(rows[0], Optional)).IsEqualTo(Three);
        await Assert.That(rows[1][Optional]).IsNull();
        await Assert.That(Value(rows[1], Second)).IsEqualTo("five");
    }

    /// <summary>A dotted name overrides its namespace attribute and supplies the inherited scope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FullNameOverridesNamespaceAttribute()
    {
        const string schema = """
            {"type":"record","name":"actual.Root","namespace":"ignored","fields":[
              {"name":"first","type":{"type":"record","name":"Item","fields":[{"name":"value","type":"string"}]}},
              {"name":"second","type":"actual.Item"},
              {"name":"third","type":"Item"}
            ]}
            """;
        var rows = await RoundTrip(schema, new Dictionary<string, object?> { [First] = Item("one"), [Second] = Item("two"), ["third"] = Item(Three) });

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Value(rows[0], Second)).IsEqualTo("two");
        await Assert.That(Value(rows[0], "third")).IsEqualTo(Three);
    }

    /// <summary>An explicit empty namespace resets the inherited namespace for nested definitions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyNamespaceResetsInheritedNamespace()
    {
        const string schema = """
            {"type":"record","name":"Root","namespace":"outer","fields":[
              {"name":"outerItem","type":{"type":"record","name":"Item","fields":[{"name":"value","type":"int"}]}},
              {"name":"container","type":{"type":"record","name":"Container","namespace":"","fields":[
                {"name":"first","type":{"type":"record","name":"Item","fields":[{"name":"value","type":"string"}]}},
                {"name":"second","type":"Item"}
              ]}}
            ]}
            """;
        var rows = await RoundTrip(schema, new Dictionary<string, object?>
        {
            ["outerItem"] = new Dictionary<string, object?> { [ValueName] = FirstNumber },
            ["container"] = new Dictionary<string, object?> { [First] = Item("one"), [Second] = Item("two") },
        });

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Value(rows[0], "outerItem")).IsEqualTo(FirstNumber);
        var container = (IReadOnlyDictionary<string, object?>)rows[0]["container"]!;
        await Assert.That(Value(container, First)).IsEqualTo("one");
        await Assert.That(Value(container, Second)).IsEqualTo("two");
    }

    /// <summary>Distinguishes identical short names and resolves dotted references across scopes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinguishesNamesAcrossNamespaces()
    {
        const string schema = """
            {"type":"record","name":"Root","namespace":"root","fields":[
              {"name":"text","type":{"type":"record","name":"Item","namespace":"alpha","fields":[{"name":"value","type":"string"}]}},
              {"name":"number","type":{"type":"record","name":"Item","namespace":"beta","fields":[{"name":"value","type":"int"}]}},
              {"name":"scope","type":{"type":"record","name":"Scope","namespace":"other","fields":[
                {"name":"textAgain","type":"alpha.Item"},
                {"name":"numberAgain","type":"beta.Item"}
              ]}}
            ]}
            """;
        var rows = await RoundTrip(schema, new Dictionary<string, object?>
        {
            ["text"] = Item("one"),
            ["number"] = new Dictionary<string, object?> { [ValueName] = FirstNumber },
            ["scope"] = new Dictionary<string, object?> { ["textAgain"] = Item("two"), ["numberAgain"] = new Dictionary<string, object?> { [ValueName] = SecondNumber } },
        });

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Value(rows[0], "text")).IsEqualTo("one");
        await Assert.That(Value(rows[0], "number")).IsEqualTo(FirstNumber);
        var scope = (IReadOnlyDictionary<string, object?>)rows[0]["scope"]!;
        await Assert.That(Value(scope, "textAgain")).IsEqualTo("two");
        await Assert.That(Value(scope, "numberAgain")).IsEqualTo(SecondNumber);
    }

    /// <summary>Creates a record with a string value.</summary>
    /// <param name="value">The value to store.</param>
    /// <returns>The record.</returns>
    private static Dictionary<string, object?> Item(string value) => new() { [ValueName] = value };

    /// <summary>Reads a nested record's value.</summary>
    /// <param name="row">The enclosing record.</param>
    /// <param name="name">The nested field name.</param>
    /// <returns>The nested value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object? Value(IReadOnlyDictionary<string, object?> row, string name) =>
        ((IReadOnlyDictionary<string, object?>)row[name]!)[ValueName];

    /// <summary>Writes and reads records using the supplied schema.</summary>
    /// <param name="schema">The writer and reader schema.</param>
    /// <param name="input">The records to write.</param>
    /// <returns>The decoded records.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> RoundTrip(string schema, params IReadOnlyDictionary<string, object?>[] input)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, input.ToAsyncEnumerable(), cancellationToken: CancellationToken.None);
        stream.Position = 0;
        return await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None);
    }
}
