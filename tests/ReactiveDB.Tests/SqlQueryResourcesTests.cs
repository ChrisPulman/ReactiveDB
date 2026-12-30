// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Verifies query memory and spill accounting boundaries.</summary>
public sealed class SqlQueryResourcesTests
{
    /// <summary>Budget for one resource account.</summary>
    private const long Budget = 10;

    /// <summary>Disk allowance for exercising file ownership.</summary>
    private const long SpillBudget = 1024;

    /// <summary>Bounds concurrent memory reservations and rejects invalid releases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MemoryReservationsAreBoundedAndReleased()
    {
        const long reserved = 7;
        const long excessive = Budget - reserved + 1;
        using var resources = new SqlQueryResources(Budget, Budget);
        await Assert.That(resources.TryReserve(reserved)).IsTrue();
        await Assert.That(resources.TryReserve(excessive)).IsFalse();
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(reserved);
        await Assert.That(resources.PeakMemoryReservedBytes).IsEqualTo(reserved);

        resources.Release(reserved);
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(() => resources.Release(1)).Throws<InvalidOperationException>();
        await Assert.That(() => resources.TryReserve(-1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Bounds spill reservations and tracks successful writes separately.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpillReservationsTrackWritesAndRejectInvalidReleases()
    {
        const long reserved = 8;
        const long excessive = Budget - reserved + 1;
        const long written = 6;
        using var resources = new SqlQueryResources(Budget, Budget);
        await Assert.That(resources.TryReserveSpill(reserved)).IsTrue();
        await Assert.That(resources.TryReserveSpill(excessive)).IsFalse();
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(reserved);
        await Assert.That(resources.PeakSpillReservedBytes).IsEqualTo(reserved);

        resources.RecordSpillWrite(written);
        await Assert.That(resources.SpillBytesWritten).IsEqualTo(written);
        resources.ReleaseSpill(reserved);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(() => resources.ReleaseSpill(1)).Throws<InvalidOperationException>();
        await Assert.That(() => resources.TryReserveSpill(-1)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Disposal clears reservations and rejects new accounting work.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisposalClearsReservationsAndPreventsNewReservations()
    {
        var resources = new SqlQueryResources(Budget, Budget);
        await Assert.That(resources.TryReserve(Budget)).IsTrue();
        await Assert.That(resources.TryReserveSpill(Budget)).IsTrue();

        resources.Dispose();
        resources.Release(Budget);
        resources.ReleaseSpill(Budget);

        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(() => resources.TryReserve(1)).Throws<ObjectDisposedException>();
        await Assert.That(() => resources.TryReserveSpill(1)).Throws<ObjectDisposedException>();
    }

    /// <summary>Applies Unix modes only on a host that supports them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherHostPolicyMatchesPlatformSupport()
    {
        var windows = OperatingSystem.IsWindows();
        var other = new SqlSpillAccess(windows);
        var path = Path.Combine(Path.GetTempPath(), $"reactivedb-access-{Guid.NewGuid():N}");
        try
        {
            if (windows)
            {
                await Assert.That(() => other.CreateDirectory(path)).Throws<PlatformNotSupportedException>();
                await Assert.That(other.CreateOptions).Throws<PlatformNotSupportedException>();
                return;
            }

            other.CreateDirectory(path);
            await Assert.That(Directory.Exists(path)).IsTrue();
            await Assert.That(other.CreateOptions().Share).IsEqualTo(FileShare.None);
        }
        finally
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path);
            }
        }
    }

    /// <summary>Checks the Unix mode of both the spill directory and file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnixSpillFileAndDirectoryAreOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var resources = new SqlQueryResources(Budget, SpillBudget);
        using var file = new SqlSpillFile(resources, sizeof(int));
        const UnixFileMode expected = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        await Assert.That(File.GetUnixFileMode(resources.SpillDirectory)).IsEqualTo(expected | UnixFileMode.UserExecute);
        await Assert.That(File.GetUnixFileMode(file.Path)).IsEqualTo(expected);
    }

    /// <summary>Retains a real cleanup error and retries after the obstruction is gone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DirectoryCleanupRecordsAnObstruction()
    {
        var resources = new SqlQueryResources(Budget, SpillBudget);
        var obstruction = Path.Combine(resources.SpillDirectory, "other-owner");
        try
        {
            using (var file = new SqlSpillFile(resources, sizeof(int)))
            {
                await File.WriteAllTextAsync(obstruction, "independent file");
            }

            await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
            await Assert.That(resources.CleanupFailures.Count).IsEqualTo(1);
            await Assert.That(File.Exists(obstruction)).IsTrue();
        }
        finally
        {
            File.Delete(obstruction);
            resources.Dispose();
        }

        await Assert.That(Directory.Exists(resources.SpillDirectory)).IsFalse();
        resources.Dispose();
    }

    /// <summary>Disposes an account if an eager source fails while opening its enumerator.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedEnumeratorCreationReleasesItsAccount()
    {
        var source = new FailingSource();
        using var scope = new SqlStatementLimits.Scope(new SqlStatementLimits { QueryMemoryBytes = Budget });
        var rows = scope.Capture(source, CancellationToken.None);

        await Assert.That(() => rows.GetAsyncEnumerator()).Throws<IOException>();

        var resources = source.Resources!;
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(() => resources.TryReserve(1)).Throws<ObjectDisposedException>();
        await Assert.That(SqlStatementLimits.Resources).IsNull();
    }

    /// <summary>An eager input whose open fails after reserving memory.</summary>
    private sealed class FailingSource : IAsyncEnumerable<Row>
    {
        /// <summary>Gets the account installed while opening the input.</summary>
        internal SqlQueryResources? Resources { get; private set; }

        /// <inheritdoc/>
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            Resources = SqlStatementLimits.Resources!;
            _ = Resources.TryReserve(Budget);
            throw new IOException("Cannot open query input.");
        }
    }
}
