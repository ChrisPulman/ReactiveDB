// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Table state after replaying checkpoint and commit actions.</summary>
internal sealed class DeltaLogState
{
    /// <summary>Actions that do not change the rows of a snapshot.</summary>
    private static readonly string[] InformationalActions = ["commitInfo", "txn", "domainMetadata", "cdc"];

    /// <summary>Live files by path and deletion vector identity.</summary>
    private readonly HashSet<DeltaFile> _files =
#if NET11_0_OR_GREATER
        [with(DeltaFile.IdentityComparer.Instance)];
#else
        new(DeltaFile.IdentityComparer.Instance);
#endif

    /// <summary>Active protocol, or null before its first action.</summary>
    private DeltaProtocol? _protocol;

    /// <summary>Active schema, or null before its first action.</summary>
    private DeltaTableMetadata? _metadata;

    /// <summary>Gets the active protocol after a completed commit.</summary>
    internal DeltaProtocol Protocol => _protocol!;

    /// <summary>Gets the active schema after a completed commit.</summary>
    internal DeltaTableMetadata Metadata => _metadata!;

    /// <summary>Separates the action name from its body.</summary>
    /// <param name="root">Action wrapper.</param>
    /// <returns>The only action.</returns>
    /// <exception cref="FormatException">Action wrapper is invalid.</exception>
    internal static JsonProperty Unwrap(JsonElement root)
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
        return properties.MoveNext() ? throw new FormatException("Delta action contains multiple keys.") : action;
    }

    /// <summary>Applies one commit action.</summary>
    /// <param name="action">Commit action.</param>
    /// <exception cref="NotSupportedException">Action is unsupported.</exception>
    internal void Apply(JsonProperty action)
    {
        switch (action.Name)
        {
            case "protocol":
            {
                _protocol = DeltaReaderProtocol.Parse(action.Value);
                break;
            }

            case "metaData":
            {
                _metadata = DeltaTableMetadata.Parse(action.Value);
                break;
            }

            case "add":
            {
                var file = ReadFile(action.Value);
                if (!_files.Add(file))
                {
                    _ = _files.Remove(file);
                    _ = _files.Add(file);
                }

                break;
            }

            case "remove":
            {
                _ = _files.Remove(ReadFile(action.Value));
                break;
            }

            default:
            {
                if (!Array.Exists(InformationalActions, action.NameEquals))
                {
                    throw new NotSupportedException($"Unsupported Delta action '{action.Name}'.");
                }

                break;
            }
        }
    }

    /// <summary>Applies one action of a checkpoint, where every state value occurs once and removed files are only tombstones.</summary>
    /// <param name="action">Checkpoint action.</param>
    /// <exception cref="FormatException">The checkpoint repeats a value.</exception>
    internal void ApplyCheckpoint(JsonProperty action)
    {
        switch (action.Name)
        {
            case "remove":
                return;
            case "add":
            {
                if (!_files.Add(ReadFile(action.Value)))
                {
                    throw new FormatException("A Delta checkpoint repeats a live file.");
                }

                return;
            }

            case "protocol" when _protocol is not null:
            case "metaData" when _metadata is not null:
                throw new FormatException("A Delta checkpoint repeats its protocol or metadata.");
            default:
            {
                Apply(action);
                return;
            }
        }
    }

    /// <summary>Applies one action of a checkpoint sidecar.</summary>
    /// <param name="action">Sidecar action.</param>
    /// <exception cref="FormatException">The action is not a file action or repeats a live file.</exception>
    internal void ApplySidecar(JsonProperty action)
    {
        if (action.Name is not ("add" or "remove"))
        {
            throw new FormatException("A Delta checkpoint sidecar can contain only file actions.");
        }

        ApplyCheckpoint(action);
    }

    /// <summary>Checks the state at a version boundary.</summary>
    /// <exception cref="FormatException">Initial metadata or protocol is missing.</exception>
    /// <exception cref="NotSupportedException">The metadata or a file requires a feature that the protocol does not enable.</exception>
    internal void CompleteVersion()
    {
        if (_protocol is null || _metadata is null)
        {
            throw new FormatException("Delta snapshot requires protocol and metadata in its initial commit or checkpoint.");
        }

        if (!_protocol.TimestampNtz && _metadata.Partitions.ContainsValue("timestamp_ntz"))
        {
            throw new NotSupportedException("Delta timestamp_ntz requires the timestampNtz table feature.");
        }

        if (!_protocol.ColumnMapping && _metadata.Mapping is not null)
        {
            throw new NotSupportedException("A Delta column mapping mode requires the columnMapping table feature.");
        }
    }

    /// <summary>Gets the live files in ordinal path order.</summary>
    /// <returns>The files of the completed snapshot.</returns>
    /// <exception cref="FormatException">One data file is live with two different deletion vectors.</exception>
    /// <exception cref="NotSupportedException">A deletion vector is not enabled or has unsupported storage.</exception>
    internal DeltaFile[] GetFiles()
    {
        var files = new DeltaFile[_files.Count];
        _files.CopyTo(files);
        Array.Sort(files, static (left, right) => StringComparer.Ordinal.Compare(left.Path, right.Path));
        for (var index = 0; index < files.Length; index++)
        {
            var file = files[index];
            if (index > 0 && file.Path == files[index - 1].Path)
            {
                throw new FormatException("A Delta data file is live with more than one deletion vector.");
            }

            if (file.Deletions is null)
            {
                continue;
            }

            RequireDeletionVectors();
            _ = file.Deletions.ResolvePath();
        }

        return files;
    }

    /// <summary>Reads and validates a file action.</summary>
    /// <param name="value">File action.</param>
    /// <returns>The file.</returns>
    /// <exception cref="FormatException">File path is missing.</exception>
    private DeltaFile ReadFile(JsonElement value)
    {
        if (_protocol is not null && value.TryGetProperty("deletionVector", out var vector) && vector.ValueKind != JsonValueKind.Null)
        {
            RequireDeletionVectors();
        }

        var path = value.GetProperty("path").GetString() ?? throw new FormatException("Missing Delta data path.");
        DeltaPath.Validate(path);
        return new(path, DeltaLakeSnapshot.ReadPartitions(value), DeltaDeletionVector.Parse(value));
    }

    /// <summary>Requires the deletion vector feature.</summary>
    /// <exception cref="NotSupportedException">The active protocol does not enable deletion vectors.</exception>
    private void RequireDeletionVectors()
    {
        if (!Protocol.DeletionVectors)
        {
            throw new NotSupportedException("Delta deletion vectors require the deletionVectors table feature.");
        }
    }
}
