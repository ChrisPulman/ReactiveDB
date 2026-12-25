// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded file pattern resolution inside an explicit grant.</summary>
public sealed class FilePatternTests
{
    /// <summary>First nested fixture path.</summary>
    private const string FirstFile = "parts/a/f1.csv";

    /// <summary>Second nested fixture path.</summary>
    private const string SecondFile = "parts/b/f2.csv";

    /// <summary>Resolves recursive, directory and leaf patterns in deterministic literal order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandsRecursivePatternsAndPreservesDuplicates()
    {
        using var root = new TransferRoot();
        await CreateFilesAsync(root);
        var files = SqlFileAccess.Grant(root.Path)!;
        var actual = SqlFilePatterns.Resolve(files, ["parts/**/f[13].csv", "parts/[ab]/f?.csv", FirstFile], CancellationToken.None);
        string[] expected =
        [
            FullPath(root, "parts/a/deep/f3.csv"),
            FullPath(root, FirstFile),
            FullPath(root, "parts/f1.csv"),
            FullPath(root, FirstFile),
            FullPath(root, SecondFile),
            FullPath(root, FirstFile),
        ];
        await AssertPathsAsync(actual, expected);
    }

    /// <summary>Characters of patterns in the name of the granted directory are ordinary ones, because only the input is a pattern.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsNameOfGrantedDirectoryLiterally()
    {
        using var root = new TransferRoot();
        var directory = Directory.CreateDirectory(root.Combine("[2026] a{1}"));
        var file = Path.Combine(directory.FullName, "f1.csv");
        await File.WriteAllTextAsync(file, "id\n1\n");
        var files = SqlFileAccess.Grant(directory.FullName)!;
        await AssertPathsAsync(SqlFilePatterns.Resolve(files, ["f?.csv", "*1.csv"], CancellationToken.None), [file, file]);
    }

    /// <summary>Character classes, ranges, negation and case-sensitive matches select the expected files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MatchesCharacterClassesAndQuestionMark()
    {
        using var root = new TransferRoot();
        await CreateFilesAsync(root);
        var files = SqlFileAccess.Grant(root.Path)!;
        var range = SqlFilePatterns.Resolve(files, ["parts/[a-b]/f[1-2].csv"], CancellationToken.None);
        await AssertPathsAsync(range, [FullPath(root, FirstFile), FullPath(root, SecondFile)]);
        var excluded = SqlFilePatterns.Resolve(files, ["parts/[ab]/f[!2].csv"], CancellationToken.None);
        await AssertPathsAsync(excluded, [FullPath(root, FirstFile)]);
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["parts/[ab]/F?.csv"], CancellationToken.None)).Throws<FileNotFoundException>();
    }

    /// <summary>Rejects unmatched and malformed patterns and observes cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingAndMalformedPatternsAndCancellation()
    {
        using var root = new TransferRoot();
        await CreateFilesAsync(root);
        var files = SqlFileAccess.Grant(root.Path)!;
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["parts/missing.csv"], CancellationToken.None)).Throws<FileNotFoundException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["parts/*/absent*.csv"], CancellationToken.None)).Throws<FileNotFoundException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["parts/[abc/f1.csv"], CancellationToken.None)).Throws<FormatException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["parts/**/*.csv"], cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects parent traversal, external absolute paths and remote inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConfinesPathsToGrantedRoot()
    {
        using var root = new TransferRoot();
        using var outside = new TransferRoot();
        var files = SqlFileAccess.Grant(root.Path)!;
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["../outside/*.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["sub/../inside.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, [outside.Combine("*.csv")], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["https://example.com/data.csv"], CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["https://example.com/*.csv"], CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses links to external directories and files, including through recursive patterns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RefusesSymbolicLinks()
    {
        using var root = new TransferRoot();
        using var outside = new TransferRoot();
        await File.WriteAllTextAsync(outside.Combine("external.csv"), "data");
        var files = SqlFileAccess.Grant(root.Path)!;
        _ = Directory.CreateSymbolicLink(root.Combine("linked"), outside.Path);
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["linked/*.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["**/*.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        Directory.Delete(root.Combine("linked"));
        _ = File.CreateSymbolicLink(root.Combine("file.csv"), outside.Combine("external.csv"));
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["file.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(() => SqlFilePatterns.Resolve(files, ["*.csv"], CancellationToken.None)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Checks paths in order, including repeated entries.</summary>
    /// <param name="actual">Resolved paths.</param>
    /// <param name="expected">Expected sequence.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertPathsAsync(string[] actual, string[] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Creates files at multiple depths in non-sorted order.</summary>
    /// <param name="root">Granted directory.</param>
    /// <returns>Test completion.</returns>
    private static async Task CreateFilesAsync(TransferRoot root)
    {
        _ = Directory.CreateDirectory(root.Combine("parts/b"));
        _ = Directory.CreateDirectory(root.Combine("parts/a/deep"));
        await File.WriteAllTextAsync(root.Combine(SecondFile), "b");
        await File.WriteAllTextAsync(root.Combine("parts/a/deep/f3.csv"), "deep");
        await File.WriteAllTextAsync(root.Combine(FirstFile), "a");
        await File.WriteAllTextAsync(root.Combine("parts/f1.csv"), "root");
    }

    /// <summary>Normalizes a fixture path to the resolver's absolute path spelling.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="relative">Relative fixture path.</param>
    /// <returns>Canonical absolute path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string FullPath(TransferRoot root, string relative) => Path.GetFullPath(root.Combine(relative));
}
