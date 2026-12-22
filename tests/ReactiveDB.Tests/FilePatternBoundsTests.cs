// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded glob traversal and malformed pattern rejection.</summary>
public sealed class FilePatternBoundsTests
{
    /// <summary>Rejects malformed classes even without matching directory entries.</summary>
    /// <param name="pattern">Malformed pattern.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[")]
    [Arguments("[!")]
    [Arguments("[]")]
    [Arguments("[!]")]
    public async Task MalformedClasses(string pattern)
    {
        using var directory = new TemporaryDirectory();
        var files = SqlFileAccess.Grant(directory.Path)!;
        await Assert.That(() => SqlFilePatterns.Resolve(files, [pattern], CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Rejects excessive recursive pattern components before walking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComponentLimit()
    {
        const int components = 129;
        using var directory = new TemporaryDirectory();
        var files = SqlFileAccess.Grant(directory.Path)!;
        var pattern = string.Join('/', Enumerable.Repeat("**", components));
        await Assert.That(() => SqlFilePatterns.Resolve(files, [pattern], CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Checks independent traversal budgets without creating a large file tree.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkLimit()
    {
        const int maximumDepth = 128;
        const int maximumEntries = 100_000;
        SqlFilePatterns.ValidateBounds(maximumDepth, maximumEntries);
        await Assert.That(static () => SqlFilePatterns.ValidateBounds(maximumDepth + 1, 0)).Throws<FormatException>();
        await Assert.That(static () => SqlFilePatterns.ValidateBounds(0, maximumEntries + 1)).Throws<FormatException>();
    }

    /// <summary>Rejects a missing starting directory as a pattern without matches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingDirectory()
    {
        using var directory = new TemporaryDirectory();
        var files = SqlFileAccess.Grant(directory.Path)!;
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["missing/*.csv"], CancellationToken.None)).Throws<FileNotFoundException>();
    }

    /// <summary>Collapses consecutive recursive components while retaining separated recursion.</summary>
    /// <param name="pattern">Recursive glob.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("**/**/foo.csv")]
    [Arguments("**/name/**/foo.csv")]
    public async Task RecursiveComponents(string pattern)
    {
        using var directory = new TemporaryDirectory();
        var nested = System.IO.Path.Combine(directory.Path, "outer", "name", "inner");
        _ = Directory.CreateDirectory(nested);
        var expected = System.IO.Path.Combine(nested, "foo.csv");
        await File.WriteAllTextAsync(expected, string.Empty);
        var files = SqlFileAccess.Grant(directory.Path)!;
        var matches = SqlFilePatterns.Resolve(files, [pattern], CancellationToken.None);
        await Assert.That(matches.Length).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(expected);
    }

    /// <summary>Matches literal bracket characters in names without parsing unrelated names as patterns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BracketsInEnumeratedFileNames()
    {
        using var directory = new TemporaryDirectory();
        var expected = System.IO.Path.Combine(directory.Path, "a[1].csv");
        await File.WriteAllTextAsync(expected, string.Empty);
        await File.WriteAllTextAsync(System.IO.Path.Combine(directory.Path, "notes[old].txt"), string.Empty);
        var files = SqlFileAccess.Grant(directory.Path)!;
        var matches = SqlFilePatterns.Resolve(files, ["*.csv"], CancellationToken.None);
        await Assert.That(matches.Length).IsEqualTo(1);
        await Assert.That(matches[0]).IsEqualTo(expected);
    }

    /// <summary>Owns one test directory.</summary>
    private sealed class TemporaryDirectory : IDisposable
    {
        /// <summary>Gets the unique temporary directory path.</summary>
        internal string Path { get; } = Directory.CreateTempSubdirectory("ReactiveDB-pattern-").FullName;

        /// <summary>Removes the owned temporary directory.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);
    }
}
