// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks raw nullable-pair payloads during Avro reader-schema resolution.</summary>
public sealed class AvroNullableResolutionTests
{
    /// <summary>Resolves nullable pairs regardless of null branch ordering.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <param name="missing">Whether the writer selects its null branch.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[\"null\",\"int\"]", "[\"null\",\"long\"]", false)]
    [Arguments("[\"int\",\"null\"]", "[\"null\",\"long\"]", false)]
    [Arguments("[\"null\",\"int\"]", "[\"long\",\"null\"]", false)]
    [Arguments("[\"int\",\"null\"]", "[\"long\",\"null\"]", false)]
    [Arguments("[\"null\",\"int\"]", "[\"null\",\"long\"]", true)]
    [Arguments("[\"int\",\"null\"]", "[\"null\",\"long\"]", true)]
    [Arguments("[\"null\",\"int\"]", "[\"long\",\"null\"]", true)]
    [Arguments("[\"int\",\"null\"]", "[\"long\",\"null\"]", true)]
    public async Task NullablePairsRetainRawPayloads(string writer, string reader, bool missing)
    {
        const int input = 42;
        var value = await AvroResolutionFixture.ValueAsync(writer, reader, missing ? null : input);
        if (missing)
        {
            await Assert.That(value).IsNull();
        }
        else
        {
            await Assert.That(value).IsEqualTo((object)(long)input);
            await Assert.That(value).IsTypeOf<long>();
        }
    }

    /// <summary>Wraps scalar writers in raw nullable readers and unwraps selected nullable writers.</summary>
    /// <param name="writer">Writer field schema.</param>
    /// <param name="reader">Reader field schema.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("\"int\"", "[\"null\",\"long\"]")]
    [Arguments("\"int\"", "[\"long\",\"null\"]")]
    [Arguments("[\"null\",\"int\"]", "\"long\"")]
    [Arguments("[\"int\",\"null\"]", "\"long\"")]
    public async Task ScalarAndNullablePairsResolveWithoutTags(string writer, string reader)
    {
        const int input = 7;
        var value = await AvroResolutionFixture.ValueAsync(writer, reader, input);
        await Assert.That(value).IsEqualTo((object)(long)input);
        await Assert.That(value).IsTypeOf<long>();
    }

    /// <summary>Rejects a selected null branch when the reader has no null branch.</summary>
    /// <param name="writer">Nullable writer declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("[\"null\",\"int\"]")]
    [Arguments("[\"int\",\"null\"]")]
    public async Task NullCannotResolveToRequiredValue(string writer) =>
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(writer, "\"long\"", null)).Throws<InvalidDataException>();
}
