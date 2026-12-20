// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>An immutable Delta transaction-log snapshot for unpartitioned Parquet tables.</summary>
[DebuggerDisplay("Version = {Version}, Files = {_files.Length}")]
public sealed class DeltaLakeSnapshot
{
    /// <summary>Active data paths.</summary>
    private readonly string[] _files;

    /// <summary>Initializes a new instance of the <see cref="DeltaLakeSnapshot"/> class.</summary>
    /// <param name="version">Transaction version.</param>
    /// <param name="files">Active paths.</param>
    private DeltaLakeSnapshot(long version, string[] files)
    {
        Version = version;
        _files = files;
    }

    /// <summary>Gets the inclusive transaction version.</summary>
    public long Version { get; }

    /// <summary>Gets active relative data paths.</summary>
    public IReadOnlyList<string> ActiveFiles => Array.AsReadOnly(_files);

    /// <summary>Replays contiguous JSON commits from zero through the requested version.</summary>
    /// <param name="version">Inclusive version.</param>
    /// <param name="resolver">Opens caller-owned resources by relative log or data path; returned streams are disposed.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The validated active-file snapshot.</returns>
    /// <exception cref="FormatException">Initial metadata or protocol is missing.</exception>
    public static async Task<DeltaLakeSnapshot> LoadAsync(long version, Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        ArgumentNullException.ThrowIfNull(resolver);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var protocol = false;
        var metadata = false;
        long current = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = $"_delta_log/{current.ToString("D20", CultureInfo.InvariantCulture)}.json";
            await using var stream = await resolver(path, cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(stream, leaveOpen: true);
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                using var document = JsonDocument.Parse(line);
                Apply(document.RootElement, active, ref protocol, ref metadata);
            }

            if (!protocol || !metadata)
            {
                throw new FormatException("Delta snapshot requires protocol and metadata in its initial commit.");
            }

            if (current == version)
            {
                break;
            }

            current++;
        }

        var paths = new string[active.Count];
        active.CopyTo(paths);
        Array.Sort(paths, StringComparer.Ordinal);
        return new(version, paths);
    }

    /// <summary>Reads active Parquet rows through a caller resolver.</summary>
    /// <param name="resolver">Resource resolver.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Active rows.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return ReadCoreAsync(resolver, cancellationToken);
    }

    /// <summary>Applies one log action.</summary>
    /// <param name="root">Action wrapper.</param>
    /// <param name="active">Active paths.</param>
    /// <param name="protocol">Protocol seen.</param>
    /// <param name="metadata">Metadata seen.</param>
    /// <exception cref="FormatException">Action wrapper is invalid.</exception>
    /// <exception cref="NotSupportedException">Action is unsupported.</exception>
    private static void Apply(JsonElement root, HashSet<string> active, ref bool protocol, ref bool metadata)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("Delta action must be an object.");
        }

        var properties = root.EnumerateObject();
        if (!properties.MoveNext())
        {
            throw new FormatException("Delta action is empty.");
        }

        var action = properties.Current;
        if (properties.MoveNext())
        {
            throw new FormatException("Delta action contains multiple keys.");
        }

        switch (action.Name)
        {
            case "protocol":
            {
                ValidateProtocol(action.Value);
                protocol = true;
                break;
            }

            case "metaData":
            {
                ValidateMetadata(action.Value);
                metadata = true;
                break;
            }

            case "add" or "remove":
            {
                ApplyFile(action.Value, action.Name == "add", active);
                break;
            }

            case "commitInfo" or "txn":
                break;
            default:
                throw new NotSupportedException($"Unsupported Delta action '{action.Name}'.");
        }
    }

    /// <summary>Validates the reader protocol.</summary>
    /// <param name="value">Protocol action.</param>
    /// <exception cref="NotSupportedException">Protocol requires unsupported features.</exception>
    private static void ValidateProtocol(JsonElement value)
    {
        if (value.GetProperty("minReaderVersion").GetInt32() != 1 || value.GetProperty("minWriterVersion").GetInt32() < 1
            || value.TryGetProperty("readerFeatures", out _) || value.TryGetProperty("writerFeatures", out _))
        {
            throw new NotSupportedException("Delta protocol features require an unsupported reader.");
        }
    }

    /// <summary>Validates table metadata.</summary>
    /// <param name="value">Metadata action.</param>
    /// <exception cref="NotSupportedException">Table features are unsupported.</exception>
    private static void ValidateMetadata(JsonElement value)
    {
        if (value.GetProperty("format").GetProperty("provider").GetString() != "parquet"
            || value.GetProperty("partitionColumns").GetArrayLength() != 0)
        {
            throw new NotSupportedException("Only unpartitioned Parquet Delta tables are supported.");
        }

        if (value.TryGetProperty("configuration", out var configuration))
        {
            foreach (var property in configuration.EnumerateObject())
            {
                if (property.Name.StartsWith("delta.", StringComparison.Ordinal))
                {
                    throw new NotSupportedException("Delta table feature configuration is unsupported.");
                }
            }
        }
    }

    /// <summary>Updates active data paths.</summary>
    /// <param name="value">File action.</param>
    /// <param name="add">Whether this adds a path.</param>
    /// <param name="active">Active paths.</param>
    /// <exception cref="NotSupportedException">File features are unsupported.</exception>
    /// <exception cref="FormatException">File path is missing.</exception>
    private static void ApplyFile(JsonElement value, bool add, HashSet<string> active)
    {
        if (value.TryGetProperty("deletionVector", out var vector) && vector.ValueKind != JsonValueKind.Null)
        {
            throw new NotSupportedException("Delta deletion vectors are unsupported.");
        }

        var dataPath = value.GetProperty("path").GetString() ?? throw new FormatException("Missing Delta data path.");
        ValidatePath(dataPath);
        if (add)
        {
            if (value.TryGetProperty("partitionValues", out var partitions) && partitions.EnumerateObject().MoveNext())
            {
                throw new NotSupportedException("Partition values are unsupported.");
            }

            _ = active.Add(dataPath);
        }
        else
        {
            _ = active.Remove(dataPath);
        }
    }

    /// <summary>Rejects absolute or escaping paths before invoking a data resolver.</summary>
    /// <param name="path">The action path.</param>
    /// <exception cref="FormatException">The path escapes its resource scope.</exception>
    private static void ValidatePath(string path)
    {
        var decoded = Uri.UnescapeDataString(path);
        if (string.IsNullOrWhiteSpace(decoded) || decoded.Contains(':') || decoded.Contains('\\') || decoded.StartsWith('/')
)
        {
            throw new FormatException("Delta data paths must be safe relative paths.");
        }

        foreach (var segment in decoded.Split('/'))
        {
            if (segment is ".." or "." or "")
            {
                throw new FormatException("Delta path contains an unsafe segment.");
            }
        }
    }

    /// <summary>Reads active Parquet files using only the supplied resource resolver.</summary>
    /// <param name="resolver">Opens relative data paths; returned streams are disposed.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Active data rows in ordinal path order.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCoreAsync(
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var path in _files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = await resolver(path, cancellationToken).ConfigureAwait(false);
            await foreach (var row in Parquet.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }
        }
    }
}
