// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Files.Lake;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Creates further entries for a file or lake table: an older state, chosen fields, or another schema.</summary>
internal static class FileViews
{
    /// <summary>Shows a lake table the way it was.</summary>
    /// <param name="relation">Lake table.</param>
    /// <param name="point">State.</param>
    /// <returns>The entry.</returns>
    internal static FileRelation At(FileRelation relation, LakePoint point)
    {
        var isDelta = relation.Origin.Kind is FileKind.Delta;
        var id = point.Id?.ToString(CultureInfo.InvariantCulture);
        var name = point.Reference ?? (isDelta ? $"v{id}" : id);
        var detail = point.Reference is { } reference ? $"at {reference}" : $"{(isDelta ? "version" : "snapshot")} {id}";
        return Create(relation, name ?? "current", detail, relation.Origin with { Point = point });
    }

    /// <summary>Finds the state of a lake table at a time.</summary>
    /// <param name="origin">Lake table.</param>
    /// <param name="time">Time.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The state, or null when the table is newer.</returns>
    internal static async Task<LakePoint?> FindAsync(FileOrigin origin, DateTimeOffset time, CancellationToken cancellationToken)
    {
        var id = origin.Kind is FileKind.Delta
            ? (await DeltaLog.ReadAsync(origin.Path, null, cancellationToken).ConfigureAwait(false)).At(time)?.Number
            : (await IcebergMetadata.ReadAsync(origin.Path, cancellationToken).ConfigureAwait(false)).At(time);
        return id is null ? null : new(id);
    }

    /// <summary>Shows chosen columns and nested fields of a Parquet or ORC file.</summary>
    /// <param name="relation">File.</param>
    /// <param name="fields">Fields.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FileRelation Select(FileRelation relation, FileFields fields) =>
        Create(relation, "columns", State.StatusText.Count(fields.Paths.Length, "chosen column"), relation.Origin with { Fields = fields });

    /// <summary>Converts the rows of an Avro file to another schema.</summary>
    /// <param name="relation">File.</param>
    /// <param name="schema">Schema for the reader.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FileRelation Convert(FileRelation relation, string schema) => Create(relation, "converted", "another schema", relation.Origin with { Schema = schema });

    /// <summary>Creates an entry whose name starts like the one of another entry.</summary>
    /// <param name="relation">Other entry.</param>
    /// <param name="suffix">Text added to its name.</param>
    /// <param name="detail">Text added to its format.</param>
    /// <param name="origin">What is read.</param>
    /// <returns>The entry.</returns>
    private static FileRelation Create(FileRelation relation, string suffix, string detail, FileOrigin origin)
    {
        // The stem of a file comes before its extension. A table in a directory has none.
        var name = relation.Origin.IsLake ? relation.Name : FileCompression.Stem(relation.Name);
        var format = relation.Detail.Split(" · ")[0];
        return FileRelation.Decoded(SqlName.Simple($"{name}_{suffix}", "view"), $"{format} · {detail}", origin);
    }
}
