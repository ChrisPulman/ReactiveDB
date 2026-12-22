// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises validation and resolution of Avro named schemas.</summary>
public sealed class AvroInvalidNameTests
{
    /// <summary>Rejects invalid names and namespaces on named definitions.</summary>
    /// <param name="schema">Invalid field schema.</param>
    /// <param name="hasDatum">Whether the otherwise valid schema requires a byte of data.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"record","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":123,"fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"1bad","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"bad-name","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"Good","namespace":123,"fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"Good","namespace":"1bad","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"Good","namespace":"good.bad-name","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":".Bad","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"Bad.","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"Bad..Name","fields":[]}""", false)]
    [Arguments("""{"type":"record","name":"good.1bad","fields":[]}""", false)]
    [Arguments("""{"type":"enum","symbols":["A"]}""", true)]
    [Arguments("""{"type":"enum","name":false,"symbols":["A"]}""", true)]
    [Arguments("""{"type":"enum","name":"bad-name","symbols":["A"]}""", true)]
    [Arguments("""{"type":"fixed","size":1}""", true)]
    [Arguments("""{"type":"fixed","name":null,"size":1}""", true)]
    [Arguments("""{"type":"fixed","name":"1bad","size":1}""", true)]
    public async Task RejectsInvalidDefinitions(string schema, bool hasDatum)
    {
        await using var stream = AvroFixture.Open(schema, hasDatum ? [0] : []);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects duplicate definitions, primitive collisions and unresolved references.</summary>
    /// <param name="schema">Invalid field schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""
        {"type":"record","name":"O","fields":[{"name":"a","type":{"type":"record","name":"n.D","fields":[]}},
                      {"name":"b","type":{"type":"record","name":"D","namespace":"n","fields":[]}}]}
        """)]
    [Arguments("""{"type":"record","name":"int","fields":[]}""")]
    [Arguments("\"Unknown\"")]
    [Arguments("""{"type":"record","name":"O","fields":[{"name":"a","type":{"type":"record","name":"Defined","fields":[]}},{"name":"b","type":"defined"}]}""")]
    [Arguments("""{"type":"record","name":"O","fields":[{"name":"a","type":"Later"},{"name":"b","type":{"type":"record","name":"Later","fields":[]}}]}""")]
    [Arguments("""{"type":"record","name":"O","fields":[{"name":"a","type":{"type":"record","name":"ns.Defined","fields":[]}},{"name":"b","type":"other.Defined"}]}""")]
    public async Task RejectsInvalidReferencesAndDuplicateNames(string schema)
    {
        await using var stream = AvroFixture.Open(schema, []);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }
}
