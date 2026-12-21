// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks attachment path authorization and failed attachment publication.</summary>
public sealed class SqlAttachmentBoundaryTests
{
    /// <summary>Alias used by the fixture.</summary>
    private const string Alias = "warehouse";

    /// <summary>Paths require an explicitly configured attachment root.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PathWithoutRootIsDenied()
    {
        await using var connection = new DatabaseConnection(new Database());
        await Assert.That(async () => await connection.AttachAsync(Alias, "warehouse.dbrx", false, CancellationToken.None)).Throws<UnauthorizedAccessException>();
        await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
    }

    /// <summary>Parent traversal and absolute sibling paths cannot escape the root.</summary>
    /// <param name="absolute">Whether to supply an absolute path.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EscapingPathsAreDenied(bool absolute)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            await using var connection = new DatabaseConnection(new Database(), root);
            var path = absolute ? Path.GetFullPath(Path.Combine(root, "..", "outside.dbrx")) : "../outside.dbrx";
            await Assert.That(async () => await connection.AttachAsync(Alias, path, false, CancellationToken.None)).Throws<UnauthorizedAccessException>();
            await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>A missing read-only file is never created or published.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task MissingReadOnlyFileIsNotPublished()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            await using var connection = new DatabaseConnection(new Database(), root);
            await Assert.That(async () => await connection.AttachAsync(Alias, "missing.dbrx", true, CancellationToken.None)).Throws<FileNotFoundException>();
            await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Combine(root, "missing.dbrx"))).IsFalse();
            await connection.AttachAsync(Alias, new Database(), false, CancellationToken.None);
            await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Unsupported file extensions fail before publication.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task WrongExtensionIsRejected()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        try
        {
            await using var connection = new DatabaseConnection(new Database(), root);
            await Assert.That(async () => await connection.AttachAsync(Alias, "wrong.txt", false, CancellationToken.None)).Throws<ArgumentException>();
            await Assert.That(connection.AttachedDatabases.Count).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Combine(root, "wrong.txt"))).IsFalse();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
