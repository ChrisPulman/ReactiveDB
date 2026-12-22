// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that nested shape failures expose only declared target paths and safe reasons.</summary>
public sealed class NestedPolicyShapeIsolationTests
{
    /// <summary>Preserves a deep unknown-union reason without exposing source names or payloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeepUnknownUnionMemberDoesNotLeakSource()
    {
        const string sourceTag = "private_unknown_tag";
        const string sourceValue = "private_union_payload";
        const string expected = "Cannot convert nested value at $.Outer[2].Item. Unknown union member.";
        var column = new SqlColumn("v STRUCT(Outer TUPLE(INTEGER, STRUCT(Item UNION(Known VARCHAR))))", [], []);
        var member = new Dictionary<string, object?> { [sourceTag] = sourceValue };
        var item = new Dictionary<string, object?> { ["Item"] = member };
        var source = new Dictionary<string, object?> { ["Outer"] = new object?[] { 1, item } };

        var error = await Assert.That(() => column.ConvertValue(source)).Throws<FormatException>();

        await Assert.That(error!.Message).IsEqualTo(expected);
        foreach (var secret in new[] { sourceTag, sourceValue })
        {
            await Assert.That(error.Message.Contains(secret, StringComparison.Ordinal)).IsFalse();
            await Assert.That(error.ToString().Contains(secret, StringComparison.Ordinal)).IsFalse();
        }
    }

    /// <summary>Does not append arbitrary exception text while joining nested target path segments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PathCompositionDoesNotJoinArbitraryExceptionText()
    {
        const string privateMessage = "private source text at $.Forged";
        const string expected = "Cannot convert nested value at $.Outer[2].Item.";
        var cause = new FormatException(privateMessage);
        cause.Data[typeof(SqlConversionPath)] = privateMessage;
        var leaf = SqlConversionPath.Field("Item", cause);
        var error = SqlConversionPath.Field("Outer", SqlConversionPath.Index(1, leaf));

        await Assert.That(error.Message).IsEqualTo(expected);
        await Assert.That(error.ToString().Contains(privateMessage, StringComparison.Ordinal)).IsFalse();
    }
}
