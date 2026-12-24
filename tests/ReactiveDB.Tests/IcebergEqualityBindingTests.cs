// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks schema binding and nested equality value extraction.</summary>
public class IcebergEqualityBindingTests
{
    /// <summary>The nested record component name.</summary>
    private const string RecordName = "record";

    /// <summary>The nested leaf component name.</summary>
    private const string ValueName = "value";

    /// <summary>The repeated path component name.</summary>
    private const string FieldName = "field";

    /// <summary>The second equality identifier.</summary>
    private const int SecondId = 2;

    /// <summary>The third equality identifier.</summary>
    private const int ThirdId = 3;

    /// <summary>The sample numeric field value.</summary>
    private const int SampleValue = 42;

    /// <summary>The maximum accepted component depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>The first rejected component depth.</summary>
    private const int InvalidDepth = MaximumDepth + 1;

    /// <summary>Rejects an undersized lookup buffer before writing any cells.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsShortDestination()
    {
        var binding = new IcebergEqualityBinding(RecordName, [1], static (_, _) => [FieldName], false);
        var row = new Dictionary<string, object?> { [FieldName] = SampleValue };
        await Assert.That(() => binding.Read(row, [])).Throws<ArgumentException>();
    }

    /// <summary>Checks that binding copies paths and resolves each identifier in order.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task CopiesResolvedPathsAndReadsOrderedValues()
    {
        var components = new List<string> { RecordName, ValueName };
        var calls = new List<string>();
        var binding = new IcebergEqualityBinding(
            "data",
            [SecondId, 1],
            (path, id) =>
            {
                calls.Add($"{path}:{id}");
                return id == SecondId ? components : ["other"];
            },
            false);
        components[0] = "changed";
        object?[] values = [null, null];
        var row = new Dictionary<string, object?>(StringComparer.Ordinal) { [RecordName] = new Dictionary<string, object?> { [ValueName] = SampleValue }, ["other"] = "text" };
        binding.Read(row, values);
        await Assert.That(values[0]).IsEqualTo(SampleValue);
        await Assert.That(values[1]).IsEqualTo("text");
        await Assert.That(string.Join(",", calls)).IsEqualTo("data:2,data:1");
    }

    /// <summary>Checks absent schema fields and null ancestors overwrite the destination.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsAbsentDataAndNullAncestorAsNull()
    {
        var binding = new IcebergEqualityBinding("data", [1, SecondId], static (_, id) => id == 1 ? null : [RecordName, ValueName], false);
        object?[] values = [SampleValue, SampleValue];
        binding.Read(new Dictionary<string, object?> { [RecordName] = null }, values);
        await Assert.That(values[0]).IsNull();
        await Assert.That(values[1]).IsNull();
        await Assert.That(static () => new IcebergEqualityBinding("delete", [1], static (_, _) => null, true)).Throws<FormatException>();
    }

    /// <summary>Checks malformed, excessively deep and duplicate resolved paths.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidAndDuplicatePaths()
    {
        await Assert.That(static () => new IcebergEqualityBinding("data", [1], static (_, _) => [], false)).Throws<FormatException>();
        await Assert.That(static () => new IcebergEqualityBinding("data", [1], static (_, _) => [string.Empty], false)).Throws<FormatException>();
        await Assert.That(static () => new IcebergEqualityBinding("data", [1], static (_, _) => [null!], false)).Throws<FormatException>();
        await Assert.That(static () => new IcebergEqualityBinding("data", [1], static (_, _) => CreatePath(InvalidDepth), false)).Throws<FormatException>();
        await Assert.That(static () => new IcebergEqualityBinding("data", [1, SecondId], static (_, _) => [FieldName], false)).Throws<FormatException>();
    }

    /// <summary>Checks path identity preserves components, casing and literal dots.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PreservesOrdinalComponentIdentity()
    {
        var binding = new IcebergEqualityBinding(
            "data",
            [1, SecondId, ThirdId],
            static (_, id) => id switch
            {
                1 => ["a.b"],
                SecondId => ["a", "b"],
                _ => ["A"],
            },
            true);
        object?[] values = [null, null, null];
        var row = new Dictionary<string, object?>(StringComparer.Ordinal) { ["a.b"] = 1, ["a"] = new Dictionary<string, object?> { ["b"] = SecondId }, ["A"] = ThirdId };
        binding.Read(row, values);
        await Assert.That(values[0]).IsEqualTo(1);
        await Assert.That(values[1]).IsEqualTo(SecondId);
        await Assert.That(values[SecondId]).IsEqualTo(ThirdId);
    }

    /// <summary>Checks missing components and non-record ancestors fail explicitly.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsMalformedRows()
    {
        var binding = new IcebergEqualityBinding("data", [1], static (_, _) => [RecordName, ValueName], false);
        object?[] values = [null];
        await Assert.That(() => binding.Read(new Dictionary<string, object?>(), values)).Throws<FormatException>();
        await Assert.That(() => binding.Read(new Dictionary<string, object?> { ["Record"] = null }, values)).Throws<FormatException>();
        await Assert.That(() => binding.Read(new Dictionary<string, object?> { [RecordName] = SampleValue }, values)).Throws<FormatException>();
        await Assert.That(() => binding.Read(new Dictionary<string, object?> { [RecordName] = new Dictionary<string, object?>() }, values)).Throws<FormatException>();
    }

    /// <summary>Checks the maximum accepted depth can be read without recursion.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ReadsMaximumDepth()
    {
        var binding = new IcebergEqualityBinding("data", [1], static (_, _) => CreatePath(MaximumDepth), false);
        object? value = SampleValue;
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            value = new Dictionary<string, object?> { [FieldName] = value };
        }

        object?[] values = [null];
        binding.Read((IReadOnlyDictionary<string, object?>)value!, values);
        await Assert.That(values[0]).IsEqualTo(SampleValue);
    }

    /// <summary>Creates a repeated component path without deferred enumeration.</summary>
    /// <param name="depth">The component count.</param>
    /// <returns>The complete component path.</returns>
    private static string[] CreatePath(int depth)
    {
        var path = new string[depth];
        Array.Fill(path, FieldName);
        return path;
    }
}
