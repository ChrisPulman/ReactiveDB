// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Loads the table state stored in one complete checkpoint.</summary>
/// <param name="state">Empty destination state.</param>
/// <param name="resolver">Opens relative log paths.</param>
internal sealed class DeltaCheckpointReader(DeltaLogState state, Func<string, CancellationToken, ValueTask<Stream>> resolver)
{
    /// <summary>Directory of the transaction log.</summary>
    internal const string LogDirectory = "_delta_log/";

    /// <summary>Sidecar sizes by escaped file name, in checkpoint order.</summary>
    private readonly List<(string Path, long Size)> _sidecars = [];

    /// <summary>Distinct sidecar names.</summary>
    private readonly HashSet<string> _names = [];

    /// <summary>Version in the checkpoint metadata action, or null when it is absent.</summary>
    private long? _version;

    /// <summary>Applies the action of every nonempty JSON line.</summary>
    /// <param name="stream">UTF-8 text.</param>
    /// <param name="apply">Receives each action, which is valid only during the call.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Read completion.</returns>
    internal static async Task ReadLinesAsync(Stream stream, Action<JsonProperty> apply, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            using var document = JsonDocument.Parse(line);
            apply(DeltaLogState.Unwrap(document.RootElement));
        }
    }

    /// <summary>Reads every checkpoint file and its sidecars.</summary>
    /// <param name="listing">Selected checkpoint.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Load completion.</returns>
    /// <exception cref="FormatException">The checkpoint is corrupt or inconsistent.</exception>
    /// <exception cref="NotSupportedException">The checkpoint uses a feature that the protocol does not enable.</exception>
    internal async Task LoadAsync(DeltaLogListing listing, CancellationToken cancellationToken)
    {
        foreach (var name in listing.CheckpointFiles)
        {
            await using var stream = await resolver(LogDirectory + name, cancellationToken).ConfigureAwait(false);
            if (name.EndsWith(".json", StringComparison.Ordinal))
            {
                await ReadLinesAsync(stream, Apply, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await ReadRowsAsync(stream, Apply, cancellationToken).ConfigureAwait(false);
            }
        }

        Validate(listing);
        foreach (var (path, size) in _sidecars)
        {
            await using var stream = await resolver($"{LogDirectory}_sidecars/{path}", cancellationToken).ConfigureAwait(false);
            if (stream.Length != size)
            {
                throw new FormatException("A Delta checkpoint sidecar has another size than its checkpoint declares.");
            }

            await ReadRowsAsync(stream, state.ApplySidecar, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Applies Parquet records as log actions.</summary>
    /// <param name="stream">Parquet file.</param>
    /// <param name="apply">Receives each action, which is valid only during the call.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Read completion.</returns>
    private static async Task ReadRowsAsync(Stream stream, Action<JsonProperty> apply, CancellationToken cancellationToken)
    {
        await using var rows = Parquet.ReadAsync(stream, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (await rows.MoveNextAsync().ConfigureAwait(false))
        {
            using var document = DeltaCheckpointRow.Convert(rows.Current);
            apply(DeltaLogState.Unwrap(document.RootElement));
        }
    }

    /// <summary>Reads a required integer.</summary>
    /// <param name="value">Action body.</param>
    /// <param name="name">Property name.</param>
    /// <returns>The integer.</returns>
    /// <exception cref="FormatException">The property is absent or invalid.</exception>
    private static long ReadInteger(JsonElement value, string name)
    {
        var property = DeltaPartitionSchema.ReadProperty(value, name);
        return property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var number) ? number : throw new FormatException($"A Delta checkpoint requires an integer {name}.");
    }

    /// <summary>Applies one action of a main checkpoint file.</summary>
    /// <param name="action">Checkpoint action.</param>
    /// <exception cref="FormatException">The action is malformed or repeated.</exception>
    private void Apply(JsonProperty action)
    {
        switch (action.Name)
        {
            case "checkpointMetadata":
            {
                _version = _version is null ? ReadInteger(action.Value, "version") : throw new FormatException("A Delta checkpoint repeats its checkpointMetadata action.");
                break;
            }

            case "sidecar":
            {
                var path = DeltaPartitionSchema.ReadString(DeltaPartitionSchema.ReadProperty(action.Value, "path"));
                DeltaPath.Validate(path);
                if (Uri.UnescapeDataString(path).Contains('/') || !_names.Add(path))
                {
                    throw new FormatException("Delta checkpoint sidecars require distinct file names without a directory.");
                }

                _sidecars.Add((path, ReadInteger(action.Value, "sizeInBytes")));
                break;
            }

            default:
            {
                state.ApplyCheckpoint(action);
                break;
            }
        }
    }

    /// <summary>Checks the checkpoint description after its main files.</summary>
    /// <param name="listing">Selected checkpoint.</param>
    /// <exception cref="FormatException">The actions contradict the checkpoint name.</exception>
    /// <exception cref="NotSupportedException">The protocol does not enable this checkpoint format.</exception>
    private void Validate(DeltaLogListing listing)
    {
        state.CompleteVersion();
        if (_version is null)
        {
            if (listing.CheckpointKind == DeltaLogListing.Kind.Unique || _sidecars.Count != 0)
            {
                throw new FormatException("A Delta V2 checkpoint requires a checkpointMetadata action.");
            }

            return;
        }

        if (_version != listing.CheckpointVersion || listing.CheckpointKind == DeltaLogListing.Kind.MultiPart)
        {
            throw new FormatException("The Delta checkpointMetadata action does not match the checkpoint file name.");
        }

        if (!state.Protocol.V2Checkpoint)
        {
            throw new NotSupportedException("A Delta V2 checkpoint requires the v2Checkpoint table feature.");
        }
    }
}
