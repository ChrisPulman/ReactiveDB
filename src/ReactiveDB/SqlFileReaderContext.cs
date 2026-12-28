// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Opens only local resources inside the host's SQL file grant.</summary>
[System.Diagnostics.DebuggerDisplay("{Path}")]
public sealed class SqlFileReaderContext
{
    /// <summary>Captured host grant.</summary>
    private readonly SqlFileAccess _files;

    /// <summary>Initializes a new instance of the <see cref="SqlFileReaderContext"/> class.</summary>
    /// <param name="files">Captured host grant.</param>
    /// <param name="path">SQL path literal.</param>
    internal SqlFileReaderContext(SqlFileAccess files, string path)
    {
        _files = files;
        Path = files.Resolve(path);
    }

    /// <summary>Gets the validated absolute input path.</summary>
    public string Path { get; }

    /// <summary>Opens the input or a reference relative to its directory. The caller disposes the stream.</summary>
    /// <param name="reference">Relative or absolute child path, or null for the input.</param>
    /// <returns>A read-only seekable stream.</returns>
    public Stream Open(string? reference)
    {
        var resolved = reference is null ? Path : Resolve(reference);
        return SqlFileAccess.Open(_files.ResolveLocal(resolved));
    }

    /// <summary>Opens the input. The caller disposes the stream.</summary>
    /// <returns>A read-only seekable stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Stream Open() => Open(null);

    /// <summary>Resolves a child resource, rejecting URLs, links and escapes from the grant.</summary>
    /// <param name="reference">Resource path.</param>
    /// <returns>A validated absolute filename.</returns>
    /// <exception cref="ArgumentException">The reference is null or blank.</exception>
    /// <exception cref="NotSupportedException">The reference is a remote resource.</exception>
    public string Resolve(string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (SqlFileAccess.IsRemote(reference))
        {
            throw new NotSupportedException("InterchangeUnsupported: managed SQL readers require local child resources.");
        }

        // The granted root and referenced names are literal paths, even when they contain pattern characters.
        return _files.ResolveLocal(System.IO.Path.GetFullPath(reference, System.IO.Path.GetDirectoryName(Path)!));
    }

    /// <summary>Opens a table resource relative to an input directory, retaining the same host grant.</summary>
    /// <param name="reference">Relative or absolute table resource.</param>
    /// <returns>A read-only stream owned by the caller.</returns>
    /// <exception cref="ArgumentException">The reference is null or blank.</exception>
    /// <exception cref="NotSupportedException">The resource is remote.</exception>
    public Stream OpenTableResource(string reference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        if (SqlFileAccess.IsRemote(reference))
        {
            throw new NotSupportedException("InterchangeUnsupported: managed SQL table resources must be local paths.");
        }

        return Open(System.IO.Path.GetFullPath(reference, Path));
    }
}
