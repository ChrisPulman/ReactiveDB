// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Opens files inside the directories that the host granted to extensions.</summary>
[System.Diagnostics.DebuggerDisplay("Roots = {_roots.Length}")]
public sealed class ExtensionFileAccess
{
    /// <summary>Stream buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Extension identity for errors.</summary>
    private readonly string _extension;

    /// <summary>Granted directories.</summary>
    private readonly ImmutableArray<SqlFileAccess> _roots;

    /// <summary>Whether files may be created or replaced.</summary>
    private readonly bool _writable;

    /// <summary>Initializes a new instance of the <see cref="ExtensionFileAccess"/> class.</summary>
    /// <param name="extension">Extension identity.</param>
    /// <param name="policy">Host grants.</param>
    internal ExtensionFileAccess(string extension, ExtensionHostPolicy policy)
    {
        _extension = extension;
        _roots = policy.Files;
        _writable = policy.AllowFileWrites;
    }

    /// <summary>Checks a path and returns its full form.</summary>
    /// <param name="path">Full path, or a path relative to the first granted directory.</param>
    /// <returns>Normalized path inside a granted directory.</returns>
    /// <exception cref="ExtensionException">The path is outside every granted directory or passes through a link. The error does not contain the path.</exception>
    public string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!SqlFileAccess.IsRemote(path))
        {
            foreach (var root in _roots)
            {
                if (Find(root, path) is { } full)
                {
                    return full;
                }
            }
        }

        throw Denied("The path is outside the granted directories or passes through a link.");
    }

    /// <summary>Opens an existing file for reading.</summary>
    /// <param name="path">Full path, or a path relative to the first granted directory.</param>
    /// <returns>Read-only stream owned by the caller.</returns>
    /// <exception cref="ExtensionException">The path is not granted.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Stream OpenRead(string path) => SqlFileAccess.Open(Resolve(path));

    /// <summary>Creates or replaces a file.</summary>
    /// <param name="path">Full path, or a path relative to the first granted directory.</param>
    /// <returns>Writable stream owned by the caller.</returns>
    /// <exception cref="ExtensionException">The path or write authority is not granted.</exception>
    public Stream OpenWrite(string path) => _writable
        ? new FileStream(Resolve(path), FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous)
        : throw Denied("The host policy does not grant file writes.");

    /// <summary>Resolves a path below one directory.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="path">Requested path.</param>
    /// <returns>Full path, or null when this directory does not grant it.</returns>
    private static string? Find(SqlFileAccess root, string path)
    {
        try
        {
            return root.ResolveLocal(path);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Creates a refusal.</summary>
    /// <param name="detail">Reason without the path.</param>
    /// <returns>Refusal.</returns>
    private ExtensionException Denied(string detail) => new(ExtensionErrorCode.PathDenied, _extension, ExtensionPhase.Execution, detail);
}
