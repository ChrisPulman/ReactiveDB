// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises malformed schema graphs in Avro object containers.</summary>
public sealed class AvroMalformedGraphTests
{
    /// <summary>Rejects malformed record fields, collection schemas, and type nodes.</summary>
    /// <param name="schema">Malformed JSON schema for a field type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"record","name":"nested"}""")]
    [Arguments("""{"type":"record","name":"nested","fields":null}""")]
    [Arguments("""{"type":"record","name":"nested","fields":{}}""")]
    [Arguments("""{"type":"record","name":"nested","fields":"bad"}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[null]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":["bad"]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"v"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":null,"type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":1,"type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"","type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"1bad","type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"bad-name","type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"bad.name","type":"int"}]}""")]
    [Arguments("""{"type":"record","name":"nested","fields":[{"name":"\ud800","type":"int"}]}""")]
    [Arguments("""{"type":"\udc00"}""")]
    [Arguments("""{"type":"map"}""")]
    [Arguments("""{"type":"array"}""")]
    [Arguments("""{"type":"map","values":null}""")]
    [Arguments("""{"type":"array","items":false}""")]
    [Arguments("{}")]
    [Arguments("""{"type":null}""")]
    [Arguments("""{"type":1}""")]
    [Arguments("""{"type":true}""")]
    [Arguments("1")]
    [Arguments("null")]
    [Arguments("true")]
    [Arguments("false")]
    public async Task RejectsMalformedGraph(string schema)
    {
        await using var stream = AvroFixture.Open(schema, [0]);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }
}
