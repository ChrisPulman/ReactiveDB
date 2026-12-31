// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Checks exact page recovery on both sides of the durable publication boundary.</summary>
public sealed class DurablePageCancellationTests
{
    /// <summary>Number of bytes in each distinguishable page.</summary>
    private const int PageLength = 4096;

    /// <summary>Pages persisted by the initial checkpoint.</summary>
    private const int InitialPages = 3;

    /// <summary>Pages after the seed journal commit.</summary>
    private const int SeedPages = InitialPages + 1;

    /// <summary>Number of rows staged by the attempted commit.</summary>
    private const int AddedPages = 2;

    /// <summary>Cancellation in the final row callback.</summary>
    private const int FinalRow = 2;

    /// <summary>One seed segment and one newly published segment.</summary>
    private const int PublishedSegments = 2;

    /// <summary>Version after a successful attempted commit.</summary>
    private const long CommittedVersion = 3;

    /// <summary>Version after the seed journal commit.</summary>
    private const long SeedVersion = 2;

    /// <summary>Selector for paged checkpoint operations.</summary>
    private const int PagedOperation = 2;

    /// <summary>Cancellation before the staged file barrier.</summary>
    private const int BeforeFlush = 3;

    /// <summary>Pages after a successful attempted commit.</summary>
    private const int CommittedPages = SeedPages + AddedPages;

    /// <summary>Cancellation after the staged file barrier.</summary>
    private const int AfterFlush = 4;

    /// <summary>Cancellation after the destination rename.</summary>
    private const int Published = AfterFlush + 1;

    /// <summary>Table keyed by its page ordinal.</summary>
    private static readonly TableDefinition<int, byte[]> Pages = new("pages", static page => page[0]);

    /// <summary>Cancelled durable commits recover the old generation until the publication boundary.</summary>
    /// <param name="boundary">Deterministic cancellation boundary.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(AfterFlush)]
    [Arguments(Published)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CommitRecovery(int boundary) => VerifyAsync(0, boundary);

    /// <summary>Legacy and paged checkpoints preserve every committed page across cancellation.</summary>
    /// <param name="paged">Whether to use page-framed checkpoint output.</param>
    /// <param name="boundary">Deterministic cancellation boundary.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(false, 1)]
    [Arguments(false, 2)]
    [Arguments(false, 3)]
    [Arguments(false, AfterFlush)]
    [Arguments(false, Published)]
    [Arguments(true, 0)]
    [Arguments(true, 1)]
    [Arguments(true, 2)]
    [Arguments(true, 3)]
    [Arguments(true, AfterFlush)]
    [Arguments(true, Published)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CheckpointRecovery(bool paged, int boundary) => VerifyAsync(paged ? PagedOperation : 1, boundary);

    /// <summary>Exercises one cancellation point, disposes, reopens and performs another durable commit.</summary>
    /// <param name="operation">Zero for commit, one for legacy checkpoint, two for paged checkpoint.</param>
    /// <param name="boundary">Cancellation point.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(int operation, int boundary)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "pages.dbrx");
        try
        {
            await SeedAsync(path);
            await VerifyOperationAsync(directory, path, operation, boundary);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Verifies the operation, persisted files and later writable recovery.</summary>
    /// <param name="directory">Database directory.</param>
    /// <param name="path">Database path.</param>
    /// <param name="operation">Persistence operation.</param>
    /// <param name="boundary">Cancellation boundary.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyOperationAsync(DirectoryInfo directory, string path, int operation, int boundary)
    {
        var before = Capture(directory);
        using var cancellation = new CancellationTokenSource();
        var limit = operation == 0 ? AddedPages : SeedPages;
        if (boundary == 1)
        {
            limit = 1;
        }

        var converter = new PageConverter(cancellation, limit);
        var committed = operation == 0 && boundary == Published;
        var expectedVersion = committed ? CommittedVersion : SeedVersion;
        var expectedPages = committed ? CommittedPages : SeedPages;
        var barriers = CreateBarriers(path, operation, boundary, cancellation);
        await using (var database = await DatabaseFile.OpenCoreAsync(
            path,
            Schema(converter),
            DatabaseFile.WriteFileAsync,
            CheckpointPages.WriteAsync,
            new(barriers),
            CancellationToken.None))
        {
            converter.Armed = boundary is 1 or FinalRow;
            await VerifyAttemptAsync(database, operation, boundary, cancellation);
            await Assert.That(database.Current.Version).IsEqualTo(expectedVersion);
            await VerifyPagesAsync(database, expectedPages);
            await Assert.That(barriers.Leaked).IsEqualTo(0);
            if (boundary == 0)
            {
                await Assert.That(converter.Writes).IsEqualTo(0);
            }
        }

        await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
        if (boundary != Published)
        {
            await VerifyFilesAsync(before, Capture(directory));
        }

        await VerifyReopenAsync(path, expectedVersion, expectedPages);
    }

    /// <summary>Scripts cancellation at the requested storage boundary.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="operation">Persistence operation.</param>
    /// <param name="boundary">Cancellation boundary.</param>
    /// <param name="source">Cancellation source.</param>
    /// <returns>Scripted storage barriers.</returns>
    private static ScriptedBarrierCalls CreateBarriers(string path, int operation, int boundary, CancellationTokenSource source) => new()
    {
        FailOpen = candidate => CancelAtStage(candidate, boundary == BeforeFlush, source),
        FailClose = candidate => CancelAtStage(candidate, boundary == AfterFlush, source),
        FailDirectory = _ =>
        {
            if (boundary == Published && (operation != 0 || Directory.GetFiles($"{path}.wal", "*.wal").Length == PublishedSegments))
            {
                source.Cancel();
            }

            return false;
        },
    };

    /// <summary>Cancels at the temporary file barrier without failing the barrier itself.</summary>
    /// <param name="candidate">Barrier path.</param>
    /// <param name="active">Whether this boundary is active.</param>
    /// <param name="source">Cancellation source.</param>
    /// <returns>False to preserve successful storage behavior.</returns>
    private static bool CancelAtStage(string candidate, bool active, CancellationTokenSource source)
    {
        if (active && candidate.EndsWith(".tmp", StringComparison.Ordinal))
        {
            source.Cancel();
        }

        return false;
    }

    /// <summary>Checks the attempted operation's cancellation result.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="operation">Persistence operation.</param>
    /// <param name="boundary">Cancellation boundary.</param>
    /// <param name="source">Cancellation source.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyAttemptAsync(DatabaseFile database, int operation, int boundary, CancellationTokenSource source)
    {
        if (boundary == 0 && operation != 0)
        {
            await source.CancelAsync();
        }

        if (boundary == Published)
        {
            await AttemptAsync(database, operation, boundary, source);
        }
        else
        {
            await Assert.That(async () => await AttemptAsync(database, operation, boundary, source)).Throws<OperationCanceledException>();
        }

        await Assert.That(source.IsCancellationRequested).IsTrue();
    }

    /// <summary>Checks exact persisted files.</summary>
    /// <param name="before">Original files.</param>
    /// <param name="after">Files after cancellation.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyFilesAsync(Dictionary<string, byte[]> before, Dictionary<string, byte[]> after)
    {
        await Assert.That(after.Count).IsEqualTo(before.Count);
        foreach (var (name, bytes) in before)
        {
            await Assert.That(after[name].AsSpan().SequenceEqual(bytes)).IsTrue();
        }
    }

    /// <summary>Checks reopening and a subsequent durable write.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="version">Expected recovered version.</param>
    /// <param name="count">Expected recovered pages.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyReopenAsync(string path, long version, int count)
    {
        await using (var reopened = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None))
        {
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            await VerifyPagesAsync(reopened, count);
            _ = await reopened.WriteAsync(
                async (transaction, token) => _ = await transaction.Open(Pages).InsertAsync([Page(count + 1)], token),
                CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version + 1);
        }

        await using var verified = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None);
        await Assert.That(verified.Current.Version).IsEqualTo(version + 1);
        await VerifyPagesAsync(verified, count + 1);
    }

    /// <summary>Creates an image and a later journal generation.</summary>
    /// <param name="path">Destination database.</param>
    /// <returns>Seed completion.</returns>
    private static async Task SeedAsync(string path)
    {
        await using var database = await DatabaseFile.OpenAsync(path, Schema(null), CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) => _ = await transaction.Create(Pages).InsertAsync([Page(1), Page(InitialPages - 1), Page(InitialPages)], token),
            CancellationToken.None);
        _ = await database.WriteAsync(static async (transaction, token) => _ = await transaction.Open(Pages).InsertAsync([Page(SeedPages)], token), CancellationToken.None);
    }

    /// <summary>Runs the requested persistence operation.</summary>
    /// <param name="database">Database handle.</param>
    /// <param name="operation">Operation selector.</param>
    /// <param name="boundary">Cancellation boundary.</param>
    /// <param name="source">Cancellation source.</param>
    /// <returns>Operation completion.</returns>
    private static async Task AttemptAsync(DatabaseFile database, int operation, int boundary, CancellationTokenSource source)
    {
        var token = source.Token;
        if (operation == 0)
        {
            _ = await database.WriteAsync(
                async (transaction, cancellationToken) =>
                {
                    _ = await transaction.Open(Pages).InsertAsync([Page(SeedPages + 1), Page(CommittedPages)], cancellationToken);
                    if (boundary == 0)
                    {
                        await source.CancelAsync();
                    }
                },
                token);
        }
        else if (operation == 1)
        {
            await database.CheckpointAsync(token);
        }
        else
        {
            await database.CheckpointPagedAsync(token);
        }
    }

    /// <summary>Checks every byte at each exact page key.</summary>
    /// <param name="database">Recovered database.</param>
    /// <param name="count">Expected page count.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task VerifyPagesAsync(DatabaseFile database, int count)
    {
        var rows = database.Current.Open(Pages).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(count);
        for (var ordinal = 1; ordinal <= count; ordinal++)
        {
            await Assert.That(rows[ordinal].AsSpan().SequenceEqual(Page(ordinal))).IsTrue();
        }
    }

    /// <summary>Creates a deterministic page whose complete contents depend on its ordinal.</summary>
    /// <param name="ordinal">Page key.</param>
    /// <returns>Page bytes.</returns>
    private static byte[] Page(int ordinal)
    {
        var page = new byte[PageLength];
        for (var offset = 0; offset < page.Length; offset++)
        {
            page[offset] = (byte)((offset + ordinal) % (byte.MaxValue + 1));
        }

        return page;
    }

    /// <summary>Creates generated metadata with an optional row callback.</summary>
    /// <param name="converter">Optional cancelling converter.</param>
    /// <returns>Registered schema.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static DatabaseSchema Schema(PageConverter? converter)
    {
        var metadata = converter is null
            ? CancellationPageContext.Default.ByteArrayArray
            : new CancellationPageContext(new() { Converters = { converter } }).ByteArrayArray;
        return new DatabaseSchema().Register(Pages, metadata);
    }

    /// <summary>Captures every persisted file while excluding the reusable lease marker.</summary>
    /// <param name="directory">Database directory.</param>
    /// <returns>Relative paths and contents.</returns>
    private static Dictionary<string, byte[]> Capture(DirectoryInfo directory)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (file.Extension != ".lock")
            {
                files.Add(Path.GetRelativePath(directory.FullName, file.FullName), File.ReadAllBytes(file.FullName));
            }
        }

        return files;
    }

    /// <summary>Cancels within one exact row encoding callback.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <param name="limit">Write callback at which to cancel.</param>
    private sealed class PageConverter(CancellationTokenSource source, int limit) : JsonConverter<byte[]>
    {
        /// <summary>Gets or sets a value indicating whether encoding should cancel.</summary>
        internal bool Armed { get; set; }

        /// <summary>Gets encoded row count.</summary>
        internal int Writes { get; private set; }

        /// <inheritdoc/>
        public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetBytesFromBase64();

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options)
        {
            writer.WriteBase64StringValue(value);
            Writes++;
            if (Armed && Writes == limit)
            {
                source.Cancel();
            }
        }
    }
}
