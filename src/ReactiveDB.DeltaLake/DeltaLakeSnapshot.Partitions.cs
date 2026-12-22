// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Restores typed partition columns from active transaction log entries.</summary>
public sealed partial class DeltaLakeSnapshot
{
    /// <summary>Gets isolated partition values for an active log path.</summary>
    /// <param name="path">Original relative path from <see cref="ActiveFiles"/>.</param>
    /// <returns>Typed values or an empty map for unpartitioned files.</returns>
    /// <exception cref="KeyNotFoundException">The path is not active in this version.</exception>
    public IReadOnlyDictionary<string, object?> GetPartitionValues(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ReadOnlyValues(_partitions[path]);
    }

    /// <summary>Reads only files accepted by a predicate over their typed partition values.</summary>
    /// <param name="resolver">Opens accepted relative data paths.</param>
    /// <param name="predicate">Invoked once per candidate file before opening its stream.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Rows with their logical partition columns restored.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadPartitionsAsync(
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<IReadOnlyDictionary<string, object?>, bool> predicate,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(predicate);
        return ReadCoreAsync(resolver, predicate, cancellationToken);
    }

    /// <summary>Exposes read-only partition values with isolated binary buffers.</summary>
    /// <param name="values">Bound partition values.</param>
    /// <returns>A read-only view with copies of mutable binary values.</returns>
    private static ReadOnlyDictionary<string, object?> ReadOnlyValues(Dictionary<string, object?>? values)
    {
        if (values is null)
        {
            return ReadOnlyDictionary<string, object?>.Empty;
        }

        Dictionary<string, object?>? copy = null;
        foreach (var column in values)
        {
            if (column.Value is not byte[] bytes)
            {
                continue;
            }

            copy ??= new Dictionary<string, object?>(values, values.Comparer);
            copy[column.Key] = bytes.Clone();
        }

        return (copy ?? values).AsReadOnly();
    }

    /// <summary>Retains partition strings independently of the transient action document.</summary>
    /// <param name="file">Add action.</param>
    /// <returns>Raw partition values, or null when empty.</returns>
    /// <exception cref="FormatException">Malformed map.</exception>
    private static Dictionary<string, object?>? ReadPartitions(JsonElement file)
    {
        if (!file.TryGetProperty("partitionValues", out var values))
        {
            return null;
        }

        if (values.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Delta partition values must be an object.");
        }

        Dictionary<string, object?>? result = null;
        foreach (var property in values.EnumerateObject())
        {
            result ??= [];
            if (property.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)
                || !result.TryAdd(property.Name, property.Value.GetString()))
            {
                throw new FormatException("Invalid or repeated Delta partition value.");
            }
        }

        return result;
    }

    /// <summary>Uses the final snapshot schema even if a file action precedes its metadata.</summary>
    /// <param name="active">Surviving file actions.</param>
    /// <param name="schema">Final partition schema.</param>
    /// <param name="token">Cancellation signal.</param>
    private static void BindPartitions(
        Dictionary<string, Dictionary<string, object?>?> active,
        Dictionary<string, string> schema,
        CancellationToken token)
    {
        foreach (var file in active)
        {
            token.ThrowIfCancellationRequested();
            BindFile(file.Value, schema);
        }
    }

    /// <summary>Converts one active file's partition values in place before publication.</summary>
    /// <param name="values">Raw values.</param>
    /// <param name="schema">Column types.</param>
    /// <exception cref="FormatException">The file does not match the declared partitions.</exception>
    /// <exception cref="NotSupportedException">Values have no partition schema.</exception>
    private static void BindFile(Dictionary<string, object?>? values, Dictionary<string, string> schema)
    {
        if (schema.Count == 0)
        {
            if (values is not null)
            {
                throw new NotSupportedException("Delta partition values require partition metadata.");
            }

            return;
        }

        if (values is null || values.Count != schema.Count)
        {
            throw new FormatException("Incorrect number of Delta partition values.");
        }

        foreach (var column in schema)
        {
            if (!values.TryGetValue(column.Key, out var raw))
            {
                throw new FormatException("Missing declared Delta partition value.");
            }

            values[column.Key] = DeltaPartitionValue.Parse(column.Value, (string?)raw);
        }
    }

    /// <summary>Checks the physical schema once per file before extending any rows.</summary>
    /// <param name="row">First physical row.</param>
    /// <param name="partition">Typed partition values.</param>
    /// <exception cref="FormatException">A partition name collides with a physical column.</exception>
    private static void ValidateColumns(IReadOnlyDictionary<string, object?> row, Dictionary<string, object?> partition)
    {
        foreach (var field in row.Keys)
        {
            foreach (var column in partition.Keys)
            {
                if (string.Equals(field, column, StringComparison.OrdinalIgnoreCase))
                {
                    throw new FormatException("A Delta partition column conflicts with a physical column.");
                }
            }
        }
    }

    /// <summary>Extends freshly decoded flat rows in place and copies immutable nested records.</summary>
    /// <param name="row">Physical Parquet row.</param>
    /// <param name="partition">Typed partition values.</param>
    /// <returns>The logical row.</returns>
    private static Dictionary<string, object?> AppendPartition(IReadOnlyDictionary<string, object?> row, Dictionary<string, object?> partition)
    {
        var result = row as Dictionary<string, object?> ?? new Dictionary<string, object?>(row, StringComparer.Ordinal);
        foreach (var column in partition)
        {
            result.Add(column.Key, column.Value is byte[] bytes ? bytes.Clone() : column.Value);
        }

        return result;
    }
}
