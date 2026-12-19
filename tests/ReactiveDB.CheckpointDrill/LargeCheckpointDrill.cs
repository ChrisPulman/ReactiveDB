// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.CheckpointDrill;

/// <summary>Exercises an opt-in hundreds-of-MiB round trip with observable resource ceilings.</summary>
internal static class LargeCheckpointDrill
{
    /// <summary>Bytes in a mebibyte.</summary>
    private const int MiB = 1 << 20;

    /// <summary>256 rows of one MiB each.</summary>
    private const int RowCount = 256;

    /// <summary>Number of one-row updates after seeding.</summary>
    private const int Updates = 8;

    /// <summary>Number of updates allowed to establish the file's high-water mark.</summary>
    private const int Warmup = 6;

    /// <summary>Maximum file length, including both recovery views.</summary>
    private const long MaximumFileBytes = 512L * MiB;

    /// <summary>Peak resident memory ceiling for the dedicated process.</summary>
    private const long MaximumResidentBytes = 3_584L * MiB;

    /// <summary>Maximum retained managed bytes after recovery and a full collection.</summary>
    private const long MaximumRetainedBytes = 640L * MiB;

    /// <summary>Maximum sampled managed memory above the retained snapshot baseline.</summary>
    private const long MaximumManagedOverhead = 2_048L * MiB;

    /// <summary>Minimum disk headroom required before starting.</summary>
    private const long MinimumDiskBytes = 2_048L * MiB;

    /// <summary>Size ceiling for total drill time.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(8);

    /// <summary>Managed allocation sampling interval.</summary>
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>Persisted typed table definition.</summary>
    private static readonly TableDefinition<int, CheckpointRow> Items = new("large_rows", static row => row.Id);

    /// <summary>Source-generated registration used for write and reopen.</summary>
    private static readonly DatabaseSchema Schema = new DatabaseSchema().Register(Items, CheckpointDrillJson.Default.CheckpointRowArray);

    /// <summary>Publishes, modifies and recovers a 256 MiB dataset.</summary>
    /// <returns>Completion of the large-data drill.</returns>
    /// <exception cref="IOException">Insufficient disk space for the drill.</exception>
    /// <exception cref="InvalidDataException">A resource ceiling or checkpoint assertion failed.</exception>
    internal static async Task RunAsync()
    {
        var volume = new DriveInfo(Path.GetPathRoot(Path.GetTempPath())!);
        if (volume.AvailableFreeSpace < MinimumDiskBytes)
        {
            throw new IOException("The large checkpoint drill requires at least 2 GiB of free disk space.");
        }

        var root = Directory.CreateTempSubdirectory("reactivedb-checkpoint-large-");
        var path = Path.Combine(root.FullName, "large.dbrx");
        using var timeout = new CancellationTokenSource(Deadline);
        try
        {
            long peakManaged = 0;
            long fileBytes;
            DatabaseSnapshot recovered;
            await using (new Timer(
                _ =>
                {
                    var sample = GC.GetTotalMemory(forceFullCollection: false);
                    var previous = Volatile.Read(ref peakManaged);
                    while (sample > previous)
                    {
                        var observed = Interlocked.CompareExchange(ref peakManaged, sample, previous);
                        if (observed == previous)
                        {
                            break;
                        }

                        previous = observed;
                    }
                },
                null,
                TimeSpan.Zero,
                SampleInterval))
            {
                fileBytes = await PublishAsync(path, timeout.Token).ConfigureAwait(false);
                recovered = await VerifyAsync(path, timeout.Token).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            }

            var retained = GC.GetTotalMemory(forceFullCollection: true);
            GC.KeepAlive(recovered);
            using var process = Process.GetCurrentProcess();
            var resident = process.PeakWorkingSet64;
            var overhead = peakManaged - retained;
            if (resident > MaximumResidentBytes || overhead > MaximumManagedOverhead || retained > MaximumRetainedBytes)
            {
                throw new InvalidDataException(
                    $"Large checkpoint exceeded the memory envelope: peak resident={resident}, sampled overhead={overhead}, retained managed={retained} bytes.");
            }

            await Console.Out.WriteLineAsync(
                $"PASS: {RowCount} MiB logical data, {Updates} updates, {fileBytes} file bytes, {resident} peak resident bytes, "
                + $"{peakManaged} sampled peak managed bytes, {retained} retained managed bytes, {overhead} sampled overhead bytes.").ConfigureAwait(false);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Publishes the initial image, then exercises slot rotation and reuse.</summary>
    /// <param name="path">Large fixture path.</param>
    /// <param name="token">Cancels publishing.</param>
    /// <returns>Final file length.</returns>
    /// <exception cref="InvalidDataException">The file outgrew its steady-state high-water mark.</exception>
    private static async Task<long> PublishAsync(string path, CancellationToken token)
    {
        await using var database = await DatabaseFile.OpenAsync(path, Schema, token).ConfigureAwait(false);
        var repeated = new string('x', MiB);
        var rows = new CheckpointRow[RowCount];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new(index, repeated);
        }

        _ = await database.WriteAsync(async (transaction, ct) => _ = await transaction.Create(Items).InsertAsync(rows, ct).ConfigureAwait(false), token).ConfigureAwait(false);
        await database.CheckpointFormat3Async(token).ConfigureAwait(false);
        var highWater = 0L;
        for (var update = 1; update <= Updates; update++)
        {
            var value = new string((update & 1) == 0 ? 'z' : 'y', MiB);
            _ = await database.WriteAsync(
                async (transaction, ct) => _ = await transaction.Open(Items).UpdateAsync(static row => row.Id == 0, row => row with { Value = value }, ct).ConfigureAwait(false),
                token).ConfigureAwait(false);
            await database.CheckpointFormat3Async(token).ConfigureAwait(false);
            var length = new FileInfo(path).Length;
            if (length > MaximumFileBytes || (update > Warmup && length > highWater))
            {
                throw new InvalidDataException($"Allocated checkpoint grew unexpectedly after update {update}: {length} bytes.");
            }

            highWater = length;
        }

        return highWater;
    }

    /// <summary>Verifies every recovered row and returns the held snapshot for the retained-memory baseline.</summary>
    /// <param name="path">Large fixture path.</param>
    /// <param name="token">Cancels recovery.</param>
    /// <returns>The verified recovered snapshot.</returns>
    /// <exception cref="InvalidDataException">Unexpected commit, row count or contents.</exception>
    private static async Task<DatabaseSnapshot> VerifyAsync(string path, CancellationToken token)
    {
        var recovered = await DatabaseIntegrity.CheckAsync(path, Schema, token).ConfigureAwait(false);
        var rows = recovered.Open(Items).Current.Rows;
        if (recovered.Version != Updates + 1 || rows.Count != RowCount)
        {
            throw new InvalidDataException("Large checkpoint recovered the wrong commit or row count.");
        }

        for (var key = 0; key < RowCount; key++)
        {
            var expected = key == 0 ? 'z' : 'x';
            var value = rows[key].Value;
            if (value.Length != MiB || value.AsSpan().ContainsAnyExcept(expected))
            {
                throw new InvalidDataException($"Large checkpoint recovered incorrect bytes for row {key}.");
            }
        }

        return recovered;
    }
}
