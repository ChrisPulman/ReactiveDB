// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Expands bounded local path patterns within a granted directory.</summary>
internal static class SqlFilePatterns
{
    /// <summary>Maximum directory traversal depth.</summary>
    private const int MaximumDepth = 128;

    /// <summary>Maximum visited entries per input pattern.</summary>
    private const int MaximumEntries = 100_000;

    /// <summary>Resolves input paths in literal order, retaining duplicate matches.</summary>
    /// <param name="files">Granted file access.</param>
    /// <param name="paths">Local paths and patterns.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Absolute matching file paths.</returns>
    /// <exception cref="FileNotFoundException">An input matches no files.</exception>
    /// <exception cref="UnauthorizedAccessException">A path traverses outside the grant or through links.</exception>
    /// <exception cref="FormatException">A pattern is malformed or exceeds traversal bounds.</exception>
    internal static string[] Resolve(SqlFileAccess files, string[] paths, CancellationToken token)
    {
        var output = new List<string>();
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (SqlFileAccess.IsRemote(path))
            {
                _ = files.Resolve(path);
            }

            var parts = path.Replace('\\', '/').Split('/');
            if (Array.IndexOf(parts, "..") >= 0)
            {
                throw new UnauthorizedAccessException("Input patterns cannot contain parent traversal.");
            }

            var wildcard = path.AsSpan().IndexOfAny("*?[");
            if (wildcard < 0)
            {
                var full = files.Resolve(path);
                if (!File.Exists(full))
                {
                    throw new FileNotFoundException("The input file does not exist.", full);
                }

                output.Add(full);
                continue;
            }

            var separator = path.LastIndexOfAny(['/', '\\'], wildcard);
            var parent = separator < 0 ? files.Root : Path.GetFullPath(path[..(separator + 1)], files.Root);
            _ = files.ResolveLocal(Path.Combine(parent, ".pattern-check"));
            var segments = path[(separator + 1)..].Replace('\\', '/').Split('/');
            Validate(segments);
            segments = Collapse(segments);
            var matches = new HashSet<string>(StringComparer.Ordinal);
            var state = new Traversal(files, segments, matches, token);
            Walk(state, parent, 0, 0);
            if (matches.Count == 0)
            {
                throw new FileNotFoundException("The input pattern did not match any files.", path);
            }

            var ordered = new List<string>(matches);
            ordered.Sort(StringComparer.Ordinal);
            output.AddRange(ordered);
        }

        return [.. output];
    }

    /// <summary>Validates the independent traversal depth and work budgets.</summary>
    /// <param name="depth">Current directory depth.</param>
    /// <param name="visited">Visited entries and directories.</param>
    /// <exception cref="FormatException">A traversal budget is exceeded.</exception>
    internal static void ValidateBounds(int depth, int visited)
    {
        if (depth > MaximumDepth || visited > MaximumEntries)
        {
            throw new FormatException("Input pattern traversal exceeds the supported bounds.");
        }
    }

    /// <summary>Visits one bounded directory and pattern position.</summary>
    /// <param name="state">Per-pattern traversal state.</param>
    /// <param name="directory">Current directory.</param>
    /// <param name="index">Current component.</param>
    /// <param name="depth">Traversal depth.</param>
    /// <exception cref="FormatException">Traversal bounds are exceeded.</exception>
    private static void Walk(Traversal state, string directory, int index, int depth)
    {
        state.Token.ThrowIfCancellationRequested();
        CheckBounds(state, depth);

        _ = state.Files.ResolveLocal(Path.Combine(directory, ".pattern-check"));
        if (!Directory.Exists(directory))
        {
            return;
        }

        var recursive = state.Segments[index] == "**";
        if (recursive && index + 1 < state.Segments.Length)
        {
            Walk(state, directory, index + 1, depth);
        }

        var pattern = state.Segments[index];
        foreach (var candidate in Directory.EnumerateFileSystemEntries(directory))
        {
            state.Token.ThrowIfCancellationRequested();
            CheckBounds(state, depth);

            var full = state.Files.ResolveLocal(candidate);
            if (!recursive && !SqlGlob.Match(Path.GetFileName(full), pattern, state.Token))
            {
                continue;
            }

            Visit(state, full, index, depth, recursive);
        }
    }

    /// <summary>Dispatches a validated matching entry.</summary>
    /// <param name="state">Per-pattern traversal state.</param>
    /// <param name="full">Validated entry.</param>
    /// <param name="index">Current component.</param>
    /// <param name="depth">Traversal depth.</param>
    /// <param name="recursive">Whether the current component is recursive.</param>
    private static void Visit(Traversal state, string full, int index, int depth, bool recursive)
    {
        if (Directory.Exists(full))
        {
            if (recursive || index + 1 < state.Segments.Length)
            {
                Walk(state, full, recursive ? index : index + 1, depth + 1);
            }
        }
        else if (index == state.Segments.Length - 1)
        {
            _ = state.Matches.Add(full);
        }
    }

    /// <summary>Validates pattern component counts and complete bracket classes.</summary>
    /// <param name="segments">Precomputed pattern components.</param>
    /// <exception cref="FormatException">A pattern is malformed or too deep.</exception>
    private static void Validate(string[] segments)
    {
        if (segments.Length > MaximumDepth)
        {
            throw new FormatException("Input pattern has too many components.");
        }

        foreach (var segment in segments)
        {
            ValidateClasses(segment);
        }
    }

    /// <summary>Rejects unterminated and empty bracket classes.</summary>
    /// <param name="segment">One glob component.</param>
    /// <exception cref="FormatException">A bracket class is malformed.</exception>
    private static void ValidateClasses(string segment)
    {
        for (var index = 0; index < segment.Length; index++)
        {
            if (segment[index] != '[')
            {
                continue;
            }

            var start = index + 1;
            if (start < segment.Length && segment[start] == '!')
            {
                start++;
            }

            var end = start < segment.Length ? segment.IndexOf(']', start + 1) : -1;
            if (end < 0)
            {
                throw new FormatException("Malformed input pattern bracket class.");
            }

            index = end;
        }
    }

    /// <summary>Checks bounded traversal work and depth.</summary>
    /// <param name="state">Per-pattern traversal state.</param>
    /// <param name="depth">Directory depth.</param>
    /// <exception cref="FormatException">Traversal bounds are exceeded.</exception>
    private static void CheckBounds(Traversal state, int depth)
    {
        state.Visited++;
        ValidateBounds(depth, state.Visited);
    }

    /// <summary>Collapses adjacent recursive components into one equivalent component.</summary>
    /// <param name="segments">Validated pattern components.</param>
    /// <returns>Components without redundant recursive scans.</returns>
    private static string[] Collapse(string[] segments)
    {
        var result = new List<string>(segments.Length);
        foreach (var segment in segments)
        {
            if (segment != "**" || result.Count == 0 || result[^1] != "**")
            {
                result.Add(segment);
            }
        }

        return [.. result];
    }

    /// <summary>Holds per-pattern traversal state.</summary>
    /// <param name="files">Granted access.</param>
    /// <param name="segments">Precomputed pattern components.</param>
    /// <param name="matches">Unique matching files.</param>
    /// <param name="token">Cancellation token.</param>
    private sealed class Traversal(SqlFileAccess files, string[] segments, HashSet<string> matches, CancellationToken token)
    {
        /// <summary>Gets granted access.</summary>
        internal SqlFileAccess Files { get; } = files;

        /// <summary>Gets precomputed components.</summary>
        internal string[] Segments { get; } = segments;

        /// <summary>Gets matched files.</summary>
        internal HashSet<string> Matches { get; } = matches;

        /// <summary>Gets cancellation.</summary>
        internal CancellationToken Token { get; } = token;

        /// <summary>Gets or sets visited entry count.</summary>
        internal int Visited { get; set; }
    }
}
