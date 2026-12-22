// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.IO.Enumeration;

namespace ReactiveDB;

/// <summary>Confines SQL transfer paths to one host-granted local directory.</summary>
internal sealed class SqlFileAccess
{
    /// <summary>Characters allowed in a URI scheme.</summary>
    private static readonly SearchValues<char> SchemeCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+.-");

    /// <summary>Initializes a new instance of the <see cref="SqlFileAccess"/> class.</summary>
    /// <param name="root">Canonical existing directory without a trailing separator.</param>
    private SqlFileAccess(string root)
    {
        Root = root;
        Prefix = root + Path.DirectorySeparatorChar;
    }

    /// <summary>Gets the canonical granted directory.</summary>
    internal string Root { get; }

    /// <summary>Gets the root with a trailing separator; every accepted path starts with it.</summary>
    private string Prefix { get; }

    /// <summary>Validates a host grant.</summary>
    /// <param name="directory">Existing directory, or null to disable file access.</param>
    /// <returns>The grant, or null.</returns>
    /// <exception cref="ArgumentException">The directory is a file-system root.</exception>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    internal static SqlFileAccess? Grant(string? directory)
    {
        if (directory is null)
        {
            return null;
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (root == Path.GetPathRoot(root))
        {
            throw new ArgumentException("The file transfer root cannot be a file-system root.", nameof(directory));
        }

        return Directory.Exists(root) ? new(root) : throw new DirectoryNotFoundException("The file transfer root does not exist.");
    }

    /// <summary>Recognizes URLs, URI schemes and network shares.</summary>
    /// <param name="path">Path text.</param>
    /// <returns>Whether the path names a non-local resource.</returns>
    internal static bool IsRemote(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        var colon = path.IndexOf(':');
        return colon > 1 && char.IsAsciiLetter(path[0]) && !path.AsSpan(0, colon).ContainsAnyExcept(SchemeCharacters);
    }

    /// <summary>Resolves a SQL path literal to a local path under the root.</summary>
    /// <param name="literal">Path text with SQL quote escapes removed.</param>
    /// <returns>Canonical full path.</returns>
    /// <exception cref="NotSupportedException">The path is remote, a URL or a glob.</exception>
    /// <exception cref="UnauthorizedAccessException">The path leaves the root or passes through a link.</exception>
    internal string Resolve(string literal)
    {
        if (IsRemote(literal))
        {
            throw new NotSupportedException("InterchangeUnsupported: remote paths and URLs are not supported; use a local path under the file transfer root.");
        }

        if (literal.AsSpan().IndexOfAny("*?[{") >= 0)
        {
            throw new NotSupportedException("InterchangeUnsupported: glob patterns are not supported; name one local file.");
        }

        return ResolveLocal(literal);
    }

    /// <summary>Validates a local path without interpreting discovered filenames as patterns.</summary>
    /// <param name="literal">Local filename.</param>
    /// <returns>Validated absolute path.</returns>
    /// <exception cref="UnauthorizedAccessException">The path escapes the root or traverses a link.</exception>
    internal string ResolveLocal(string literal)
    {
        var full = Path.GetFullPath(literal, Root);
        if (!full.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("The path is outside the file transfer root.");
        }

        RejectLinks(full);
        return full;
    }

    /// <summary>Expands local input literals and leaf globs in literal order.</summary>
    /// <param name="literals">Input literals, including optional leaf wildcards.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Validated full paths, retaining duplicates.</returns>
    internal string[] ResolveInputs(string[] literals, CancellationToken token)
    {
        var inputs = new List<string>(literals.Length);
        token.ThrowIfCancellationRequested();
        foreach (var literal in literals)
        {
            token.ThrowIfCancellationRequested();
            if (IsRemote(literal) || literal.AsSpan().IndexOfAny("[{") >= 0 || literal.AsSpan().IndexOfAny("*?") < 0)
            {
                inputs.Add(Resolve(literal));
                continue;
            }

            Expand(literal, inputs, token);
        }

        return [.. inputs];
    }

    /// <summary>Appends matching files in deterministic order after checking the directory.</summary>
    /// <param name="literal">Leaf pattern inside the grant.</param>
    /// <param name="inputs">Inputs in SQL order.</param>
    /// <param name="token">Transfer cancellation.</param>
    /// <exception cref="NotSupportedException">A directory contains wildcards.</exception>
    /// <exception cref="FileNotFoundException">No file matches the requested pattern.</exception>
    private void Expand(string literal, List<string> inputs, CancellationToken token)
    {
        var leaf = Path.GetFileName(literal);
        var parent = Path.GetDirectoryName(literal);
        if (parent.AsSpan().IndexOfAny("*?") >= 0)
        {
            throw new NotSupportedException("InterchangeUnsupported: wildcards are supported only in the file name.");
        }

        var directory = Path.GetFullPath(string.IsNullOrEmpty(parent) ? "." : parent, Root);
        if (!directory.Equals(Root, StringComparison.Ordinal))
        {
            directory = Resolve(directory);
        }

        var start = inputs.Count;
        foreach (var candidate in Directory.EnumerateFiles(directory))
        {
            token.ThrowIfCancellationRequested();
            if (FileSystemName.MatchesSimpleExpression(leaf, Path.GetFileName(candidate), ignoreCase: false))
            {
                inputs.Add(Resolve(candidate));
            }
        }

        if (inputs.Count == start)
        {
            throw new FileNotFoundException("The input glob did not match any files.");
        }

        inputs.Sort(start, inputs.Count - start, StringComparer.Ordinal);
    }

    /// <summary>Rejects a path whose existing components at or below the root include a symbolic link or junction.</summary>
    /// <param name="full">Canonical path under the root.</param>
    /// <exception cref="UnauthorizedAccessException">A component is a link.</exception>
    private void RejectLinks(string full)
    {
        var end = Root.Length - 1;
        while (end >= 0)
        {
            end = full.IndexOf(Path.DirectorySeparatorChar, end + 1);
            var part = end < 0 ? full : full[..end];

            // One metadata lookup per component. Output paths may not exist yet.
            var attributes = new FileInfo(part).Attributes;
            if (attributes != (FileAttributes)(-1) && (attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new UnauthorizedAccessException("Transfer paths cannot pass through links.");
            }
        }
    }
}
