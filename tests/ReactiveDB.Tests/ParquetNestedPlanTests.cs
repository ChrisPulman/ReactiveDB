// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks physical nested planning with independent schema expectations.</summary>
public sealed class ParquetNestedPlanTests
{
    /// <summary>Two fields, levels, or zero-based schema index two.</summary>
    private const int Two = 2;

    /// <summary>Plans public footer inspection results without decoding pages.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PlansInspectedSchema()
    {
        await using var stream = Fixture("1502193C480172150200350018016715020015022502180178001600190C00");
        var rows = await Parquet.ReadSchemaAsync(stream, default);
        var leaf = ParquetNestedPlan.Create(rows, default).Leaves[0];
        await Assert.That(leaf.Ordinal).IsEqualTo(0);
        await Assert.That(leaf.SchemaIndex).IsEqualTo(Two);
        await Assert.That(leaf.TopLevelFieldIndex).IsEqualTo(0);
        await Assert.That(string.Join("/", leaf.Path)).IsEqualTo("g/x");
        await Assert.That(leaf.MaxDefinitionLevel).IsEqualTo(1);
        await Assert.That(leaf.MaxRepetitionLevel).IsEqualTo(0);
        await Assert.That(leaf.RepeatedAncestorDefinitionLevels.Count).IsEqualTo(0);
    }

    /// <summary>Computes deep levels and preserves names containing separators.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PlansDeepRepeatedFields()
    {
        const int depth = 8;
        const int repeatedCount = 3;
        var rows = new List<ParquetSchemaRow> { Row("r", [], null, null, Two) };
        string[] path = [];
        for (var level = 1; level <= depth; level++)
        {
            path = [.. path, $"g{level}"];
            rows.Add(Row(path[^1], path, level == depth ? 1 : null, level <= repeatedCount ? Two : 1, level == depth ? 0 : 1));
        }

        rows.Add(Row("g1.g2", ["g1.g2"], 1, 0, 0));
        var leaves = ParquetNestedPlan.Create(rows, default).Leaves;
        path[0] = "changed";
        await Assert.That(leaves[0].Path[0]).IsEqualTo("g1");
        await Assert.That(leaves.Count).IsEqualTo(Two);
        await Assert.That(leaves[0].MaxDefinitionLevel).IsEqualTo(depth);
        await Assert.That(leaves[0].MaxRepetitionLevel).IsEqualTo(repeatedCount);
        await Assert.That(string.Join(",", leaves[0].RepeatedAncestorDefinitionLevels)).IsEqualTo("1,2,3");
        await Assert.That(leaves[1].Ordinal).IsEqualTo(1);
        await Assert.That(leaves[1].SchemaIndex).IsEqualTo(depth + 1);
        await Assert.That(leaves[1].TopLevelFieldIndex).IsEqualTo(1);
        await Assert.That(leaves[1].MaxDefinitionLevel).IsEqualTo(0);
        await Assert.That(leaves[1].Path.Count).IsEqualTo(1);
        var repeated = ParquetNestedPlan.Create([Row("r", [], null, 0, 1), Row("x", ["x"], 1, Two, 0)], default).Leaves[0];
        await Assert.That(repeated.RepeatedAncestorDefinitionLevels[0]).IsEqualTo(1);
        await Assert.That(ParquetNestedPlan.Create([Row("r", [], null, null, 0)], default).Leaves.Count).IsEqualTo(0);
    }

    /// <summary>Computes D8/R3 directly from independently encoded nested footer rows.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PlansDeepInspectedSchema()
    {
        const int expectedDefinition = 8;
        const int expectedRepetition = 3;
        await using var stream = Fixture(
            "1502199C480172150200350418016115020035041801621502003504180163150200"
            + "350218016415020035021801651502003502180166150200350218016715020015022502180178001600190C00");
        var rows = await Parquet.ReadSchemaAsync(stream, default);
        var leaf = ParquetNestedPlan.Create(rows, default).Leaves[0];
        await Assert.That(leaf.MaxDefinitionLevel).IsEqualTo(expectedDefinition);
        await Assert.That(leaf.MaxRepetitionLevel).IsEqualTo(expectedRepetition);
        await Assert.That(string.Join("/", leaf.Path)).IsEqualTo("a/b/c/d/e/f/g/x");
        await Assert.That(string.Join(",", leaf.RepeatedAncestorDefinitionLevels)).IsEqualTo("1,2,3");
    }

    /// <summary>Plans independently produced annotated list and map corpus files.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task PlansAnnotatedCorpus()
    {
        const int listDefinition = 7;
        const int listRepetition = 3;
        await using var lists = new MemoryStream(Convert.FromBase64String(
            "UEFSMRUEFTwVPEwVDBUEAAAeEAEAAABhAQUAYgEFPGMBAAAAZAEAAABlAQAAAGYVABVCFUQsFSQVBBUGFQYcGAFmGAFhFgYAAAAhLAcAAAAHbLInuwkACgEL"
            + "QP/5/+f//zwAAAMFiIZoRDQWFQQVCBUMTBUCFQQAAAQMAQAAABUAFQQVCCwVBhUEFQgVCBwYBAEAAAAYBAEAAAAWAAAAAAIEAAMVAhmcSAxzcGFya19zY2hl"
            + "bWEVBAA1AhgBYRUCFQYANQQYBGxpc3QVAgA1AhgHZWxlbWVudBUCFQYANQQYBGxpc3QVAgA1AhgHZWxlbWVudBUCFQYANQQYBGxpc3QVAgAVDCUCGAdlbGVt"
            + "ZW50JQAAFQIlABgBYgAWBhkcGSwmCBwVDBklBgQZeAFhBGxpc3QHZWxlbWVudARsaXN0B2VsZW1lbnQEbGlzdAdlbGVtZW50FQIWJBbOARbQASYIPBgBZhgB"
            + "YRYGABksFQQVBBUCABUAFQQVAgAAACbYARwVAhklCAQZGAFiFQIWBhZoFnAm2AE8GAQBAAAAGAQBAAAAFgAAGSwVBBUEFQIAFQAVBBUCAAAAFrYCFgYAGRwY"
            + "KW9yZy5hcGFjaGUuc3Bhcmsuc3FsLnBhcnF1ZXQucm93Lm1ldGFkYXRhGK0CeyJ0eXBlIjoic3RydWN0IiwiZmllbGRzIjpbeyJuYW1lIjoiYSIsInR5cGUi"
            + "OnsidHlwZSI6ImFycmF5IiwiZWxlbWVudFR5cGUiOnsidHlwZSI6ImFycmF5IiwiZWxlbWVudFR5cGUiOnsidHlwZSI6ImFycmF5IiwiZWxlbWVudFR5cGUi"
            + "OiJzdHJpbmciLCJjb250YWluc051bGwiOnRydWV9LCJjb250YWluc051bGwiOnRydWV9LCJjb250YWluc051bGwiOnRydWV9LCJudWxsYWJsZSI6dHJ1ZSwi"
            + "bWV0YWRhdGEiOnt9fSx7Im5hbWUiOiJiIiwidHlwZSI6ImludGVnZXIiLCJudWxsYWJsZSI6ZmFsc2UsIm1ldGFkYXRhIjp7fX1dfQAYSXBhcnF1ZXQtbXIg"
            + "dmVyc2lvbiAxLjguMiAoYnVpbGQgYzY1MjI3ODg2MjllNTkwYTUzZWI3OTg3NGI5NWY2YzNmZjExZjE2YykAxQIAAFBBUjE="));
        var listPlan = ParquetNestedPlan.Create(await Parquet.ReadSchemaAsync(lists, default), default);
        await Assert.That(listPlan.Leaves.Count).IsEqualTo(Two);
        await Assert.That(string.Join("/", listPlan.Leaves[0].Path)).IsEqualTo("a/list/element/list/element/list/element");
        await Assert.That(listPlan.Leaves[0].MaxDefinitionLevel).IsEqualTo(listDefinition);
        await Assert.That(listPlan.Leaves[0].MaxRepetitionLevel).IsEqualTo(listRepetition);
        await Assert.That(string.Join(",", listPlan.Leaves[0].RepeatedAncestorDefinitionLevels)).IsEqualTo("2,4,6");
        await using var maps = new MemoryStream(Convert.FromBase64String(
            "UEFSMRUAFVYVVCwVDBUAFQYVBhwYAWYYAWEWAAAAACsYAgAAAAMAAwEGGKoKAQAAAGEBBQBiAQU8YwEAAABkAQAAAGUBAAAAZhUEFSgVLEwVChUEAAAUTAEA"
            + "AAACAAAAAwAAAAQAAAAFAAAAFQAVMhU2LBUSFQQVBhUGHBgEBQAAABgEAQAAABYEAAAAGWAFAAAABQiAAgAHAAAABSQ1kgQAAAMDCKARFQAVKhUuLBUSFQAV"
            + "BhUGHBgBARgBABYEAAAAFVAFAAAABQiAAgAHAAAABSQ1kgQAAF0VBBUIFQxMFQIVBAAABAwBAAAAFQAVBBUILBUMFQQVCBUIHBgEAQAAABgEAQAAABYAAAAA"
            + "AgQAAxUEFRAVFEwVAhUEAAAIHAAAAAAAAPA/FQAVBBUILBUMFQQVCBUIHBgIAAAAAAAA8D8YCAAAAAAAAPA/FgAAAAACBAADFQIZrEgMc3Bhcmtfc2NoZW1h"
            + "FQYANQIYAWEVAhUCADUEGAlrZXlfdmFsdWUVBAAVDCUAGANrZXklAAA1AhgFdmFsdWUVAhUCADUEGAlrZXlfdmFsdWUVBAAVAiUAGANrZXkAFQAlABgFdmFs"
            + "dWUAFQIlABgBYgAVCiUAGAFjABYMGRwZXCYIHBUMGSUABhk4AWEJa2V5X3ZhbHVlA2tleRUCFgwWjAEWigEmCDwYAWYYAWEWAAAZHBUAFQAVAgAAACaSARwV"
            + "AhklBgQZWAFhCWtleV92YWx1ZQV2YWx1ZQlrZXlfdmFsdWUDa2V5FQIWEha2ARa+ASaSATwYBAUAAAAYBAEAAAAWBAAZLBUEFQQVAgAVABUEFQIAAAAm0AIc"
            + "FQAZJQAGGVgBYQlrZXlfdmFsdWUFdmFsdWUJa2V5X3ZhbHVlBXZhbHVlFQIWEhZgFmQm0AI8GAEBGAEAFgQAGRwVABUAFQIAAAAmtAMcFQIZJQQIGRgBYhUC"
            + "FgwWaBZwJrQDPBgEAQAAABgEAQAAABYAABksFQQVBBUCABUAFQQVAgAAACakBBwVChklBAgZGAFjFQIWDBaAARaIASakBDwYCAAAAAAAAPA/GAgAAAAAAADw"
            + "PxYAABksFQQVBBUCABUAFQQVAgAAABaKBRYMABkcGClvcmcuYXBhY2hlLnNwYXJrLnNxbC5wYXJxdWV0LnJvdy5tZXRhZGF0YRjhAnsidHlwZSI6InN0cnVj"
            + "dCIsImZpZWxkcyI6W3sibmFtZSI6ImEiLCJ0eXBlIjp7InR5cGUiOiJtYXAiLCJrZXlUeXBlIjoic3RyaW5nIiwidmFsdWVUeXBlIjp7InR5cGUiOiJtYXAi"
            + "LCJrZXlUeXBlIjoiaW50ZWdlciIsInZhbHVlVHlwZSI6ImJvb2xlYW4iLCJ2YWx1ZUNvbnRhaW5zTnVsbCI6ZmFsc2V9LCJ2YWx1ZUNvbnRhaW5zTnVsbCI6"
            + "dHJ1ZX0sIm51bGxhYmxlIjp0cnVlLCJtZXRhZGF0YSI6e319LHsibmFtZSI6ImIiLCJ0eXBlIjoiaW50ZWdlciIsIm51bGxhYmxlIjpmYWxzZSwibWV0YWRh"
            + "dGEiOnt9fSx7Im5hbWUiOiJjIiwidHlwZSI6ImRvdWJsZSIsIm51bGxhYmxlIjpmYWxzZSwibWV0YWRhdGEiOnt9fV19ABhJcGFycXVldC1tciB2ZXJzaW9u"
            + "IDEuOC4yIChidWlsZCBjNjUyMjc4ODYyOWU1OTBhNTNlYjc5ODc0Yjk1ZjZjM2ZmMTFmMTZjKQDOAwAAUEFSMQ=="));
        var mapPlan = ParquetNestedPlan.Create(await Parquet.ReadSchemaAsync(maps, default), default);
        const int mapLeafCount = 5;
        const int nestedMapDefinition = 4;
        await Assert.That(mapPlan.Leaves.Count).IsEqualTo(mapLeafCount);
        await Assert.That(string.Join("/", mapPlan.Leaves[Two].Path)).IsEqualTo("a/key_value/value/key_value/value");
        await Assert.That(mapPlan.Leaves[Two].MaxDefinitionLevel).IsEqualTo(nestedMapDefinition);
        await Assert.That(mapPlan.Leaves[Two].MaxRepetitionLevel).IsEqualTo(Two);
    }

    /// <summary>Rejects malformed tree metadata and canceled calls.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsMalformedPlans()
    {
        const int invalidRepetition = 3;
        var root = Row("r", [], null, null, 1);
        var leaf = Row("x", ["x"], 1, 0, 0);
        await Assert.ThrowsAsync<ArgumentNullException>(static () =>
        {
            _ = ParquetNestedPlan.Create(null!, default);
            return Task.CompletedTask;
        });
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
        {
            _ = ParquetNestedPlan.Create([root, leaf], canceled.Token);
            return Task.CompletedTask;
        });
        IReadOnlyList<ParquetSchemaRow>[] invalid =
        [
            [], [root], [root, leaf, leaf], [root, null!],
            [root, leaf with { Name = string.Empty }], [root, leaf with { Name = null! }], [root, leaf with { Path = null! }],
            [root, leaf with { Depth = Two }], [root, leaf with { Path = ["y"] }],
            [root with { PhysicalType = 1 }, leaf], [root with { PhysicalType = 1, ChildCount = 0 }], [root with { Repetition = 1 }, leaf],
            [root, leaf with { Repetition = null }], [root, leaf with { Repetition = -1 }],
            [root, leaf with { Repetition = invalidRepetition }], [root, leaf with { ChildCount = -1 }],
            [root, leaf with { PhysicalType = null }],
            [root with { ChildCount = Two }, leaf with { ChildCount = 1 }, leaf],
            [root with { ChildCount = Two }, leaf, leaf],
            [root with { ChildCount = Two }, Row("g", ["g"], null, 0, 1), Row("x", ["g", "x"], 1, 0, 0)],
        ];
        foreach (var schema in invalid)
        {
            await Assert.ThrowsAsync<FormatException>(() =>
            {
                _ = ParquetNestedPlan.Create(schema, default);
                return Task.CompletedTask;
            });
        }

        const int excessiveDepth = 65;
        var deep = new List<ParquetSchemaRow> { root };
        string[] path = [];
        for (var level = 1; level <= excessiveDepth; level++)
        {
            path = [.. path, "x"];
            deep.Add(Row("x", path, level == excessiveDepth ? 1 : null, 0, level == excessiveDepth ? 0 : 1));
        }

        await Assert.ThrowsAsync<FormatException>(() =>
        {
            _ = ParquetNestedPlan.Create(deep, default);
            return Task.CompletedTask;
        });
    }

    /// <summary>Wraps independently encoded compact metadata.</summary>
    /// <param name="hex">Encoded footer.</param>
    /// <returns>A seekable file.</returns>
    private static MemoryStream Fixture(string hex)
    {
        var footer = Convert.FromHexString(hex);
        var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream;
    }

    /// <summary>Creates explicit schema metadata.</summary>
    /// <param name="name">Node name.</param>
    /// <param name="path">Component path.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="repetition">Repetition identifier.</param>
    /// <param name="children">Child count.</param>
    /// <returns>A schema row.</returns>
    private static ParquetSchemaRow Row(string name, string[] path, long? physical, long? repetition, long children) =>
        new(name, path, path.Length, physical, null, repetition, children, null, null, null, null, null);
}
