// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Data.Results;

/// <summary>Checks paged results in memory and in a temporary file.</summary>
public sealed class ResultPagesTests
{
    /// <summary>Rows that fill many pages.</summary>
    private const int ManyRows = 20_000;

    /// <summary>A row in the middle, far from the newest rows.</summary>
    private const int MiddleRow = ManyRows / 2;

    /// <summary>Memory that forces almost everything into the file.</summary>
    private const long SmallMemory = 10_000;

    /// <summary>A file limit that is never reached.</summary>
    private const long LargeDisk = 1L << 30;

    /// <summary>Longest wait for a background load.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Rows of a small list.</summary>
    private static readonly object?[][] ListRows = [[1, 2], [3, 4]];

    /// <summary>A reader can consume rows while they are produced.</summary>
    /// <param name="memory">Bytes kept in memory.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(SmallMemory)]
    [Arguments(ResultStorage.DefaultMemory)]
    public async Task PublishesCompleteRows(long memory)
    {
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, memory, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        var writer = Task.Run(() => Fill(pages, ManyRows));
        var difference = 0L;
        for (var read = 0; read < ManyRows;)
        {
            await foreach (var row in pages.ScanAsync(read, pages.Count, CancellationToken.None))
            {
                difference += Math.Abs((int)row[0]! - read) + (row[1] is string text && text == Text(read) ? 0 : 1);
                read++;
            }
        }

        _ = await writer;
        await Assert.That(difference).IsEqualTo(0);
        await Assert.That(pages.Count).IsEqualTo(ManyRows);
        await Assert.That(() => pages.Row(ManyRows)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => pages.Scan(0, ManyRows + 1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(storage.FileBytes > 0).IsEqualTo(memory == SmallMemory);
        await Assert.That(storage.MemoryBytes).IsLessThanOrEqualTo(memory);
    }

    /// <summary>A row from the file is announced after it was loaded, without blocking the caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LoadsDistantRowsInTheBackground()
    {
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, SmallMemory, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        _ = Fill(pages, ManyRows);
        using var arrived = new SemaphoreSlim(0);
        using var subscription = pages.Changed.Subscribe(_ => arrived.Release());
        await Assert.That(pages.Row(MiddleRow)).IsNull();
        while (pages.Row(MiddleRow) is null)
        {
            await Assert.That(await arrived.WaitAsync(Patience)).IsTrue();
        }

        await Assert.That(pages.Cell(MiddleRow, 0)).IsEqualTo(MiddleRow);
        await Assert.That(pages.Cell(MiddleRow, pages.Row(MiddleRow)!.Length)).IsNull();
        await Assert.That(pages.Cell(ManyRows - 1, 0)).IsEqualTo(ManyRows - 1);
        await Assert.That(await ReadAsync(pages, 1, 1)).IsEqualTo(1);
        await Assert.That(await RowScan.ReadAsync(pages, 0, ManyRows, CancellationToken.None).CountAsync()).IsEqualTo(ManyRows);
    }

    /// <summary>A temporary file is private while it is open and disappears with the result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeavesNoFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("results");
        using (var storage = new ResultStorage(path, 0, LargeDisk))
        {
            using var pages = new ResultPages(new(), storage);
            _ = Fill(pages, ManyRows);
            await Assert.That(storage.FileBytes).IsGreaterThan(0);
            if (!OperatingSystem.IsWindows())
            {
                await Assert.That(Directory.GetFileSystemEntries(path)).IsEmpty();
                await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        await Assert.That(Directory.GetFileSystemEntries(path)).IsEmpty();
        var leftover = Path.Combine(path, $"1-old{ResultStorage.Extension}");
        await File.WriteAllTextAsync(leftover, string.Empty);
        ResultStorage.RemoveLeftovers(path);
        ResultStorage.RemoveLeftovers(directory.File("missing"));
        await Assert.That(File.Exists(leftover)).IsFalse();
    }

    /// <summary>A full disk keeps the received rows and says why there are no more.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StopsWhenStorageIsFull()
    {
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, SmallMemory, SmallMemory);
        using var pages = new ResultPages(new(), storage);
        var stored = Fill(pages, ManyRows);
        await Assert.That(stored).IsEqualTo(pages.Count);
        await Assert.That(stored).IsLessThan(ManyRows);
        await Assert.That(pages.Problem).IsEqualTo("temporary storage is full");
        await Assert.That(await ReadAsync(pages, 0, stored)).IsEqualTo(stored - 1);
        await Assert.That(pages.Add([1])).IsFalse();
        await Assert.That(pages.Cell(stored - 1, 0)).IsEqualTo(stored - 1);
    }

    /// <summary>A directory that cannot be used is a storage problem, not a failed query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsUnusableDirectory()
    {
        using var directory = new TemporaryDirectory();
        var file = directory.File("file");
        await File.WriteAllTextAsync(file, string.Empty);
        using var storage = new ResultStorage(Path.Combine(file, "results"), 0, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        await Assert.That(Fill(pages, ManyRows)).IsEqualTo(ResultPages.PageRows);
        await Assert.That(pages.Problem).StartsWith("temporary storage failed");
    }

    /// <summary>A closed result never returns rows of another result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturnsNothingAfterDispose()
    {
        var pages = new ResultPages(new());
        _ = Fill(pages, ManyRows);
        await using var scan = pages.ScanAsync(0, ManyRows, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await scan.MoveNextAsync()).IsTrue();
        pages.Dispose();
        await Assert.That(pages.Row(0)).IsNull();
        await Assert.That(async () =>
        {
            while (await scan.MoveNextAsync())
            {
                _ = scan.Current;
            }
        }).Throws<ObjectDisposedException>();
        pages.Dispose();
    }

    /// <summary>A row with a value that cannot be stored leaves the earlier rows intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsBrokenValues()
    {
        using var pages = new ResultPages(new());
        await Assert.That(pages.Add([0])).IsTrue();
        await Assert.That(() => pages.Add([1, new BrokenList()])).Throws<NotSupportedException>();
        for (var index = 1; index < ManyRows; index++)
        {
            _ = pages.Add([index]);
        }

        await Assert.That(await ReadAsync(pages, 0, ManyRows)).IsEqualTo(ManyRows - 1);
    }

    /// <summary>One million rows need little memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task KeepsMillionRowsSmall()
    {
        const int Rows = 1_000_000;
        const long Limit = 40L << 20;
        const int Kibibyte = 1024;
        using var directory = new TemporaryDirectory();
        using var storage = new ResultStorage(directory.Path, ResultStorage.DefaultMemory, LargeDisk);
        using var pages = new ResultPages(new(), storage);
        var before = GC.GetTotalMemory(true);
        for (var index = 0; index < Rows; index++)
        {
            _ = pages.Add([index, index / (double)Kibibyte, "item"]);
        }

        pages.Complete();
        var used = GC.GetTotalMemory(true) - before;
        await TestContext.Current!.OutputWriter.WriteLineAsync($"Live {used / Kibibyte:N0} KiB, pages {storage.MemoryBytes / Kibibyte:N0} KiB, file {storage.FileBytes / Kibibyte:N0} KiB");
        await Assert.That(pages.Count).IsEqualTo(Rows);
        await Assert.That(used).IsLessThan(Limit);
        await Assert.That(await ReadAsync(pages, Rows - 1, 1)).IsEqualTo(Rows - 1);
    }

    /// <summary>Lists announce replaced rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListAnnouncesReplacement()
    {
        using var list = new RowList("a", "b");
        IRowSource source = list;
        var changes = new List<int>();
        using var subscription = source.Changed!.Subscribe(changes.Add);
        await Assert.That(source.Count).IsEqualTo(0);
        list.Replace(ListRows);
        await Assert.That(source.Loaded(1)).IsSameReferenceAs(ListRows[1]);
        list.Replace(["c"], [ListRows[0]]);
        await Assert.That(source.Columns.Current).IsEquivalentTo(["c"]);
        await Assert.That(source.Row(1)).IsNull();
        await Assert.That(changes).IsEquivalentTo([IRowSource.Everything, IRowSource.Everything]);
        await Assert.That(await source.ScanAsync(0, 1, CancellationToken.None).CountAsync()).IsEqualTo(1);
    }

    /// <summary>Reads rows and checks their number.</summary>
    /// <param name="pages">Rows whose first value is their position.</param>
    /// <param name="from">First row.</param>
    /// <param name="count">Expected number of rows.</param>
    /// <returns>First value of the last row.</returns>
    private static async Task<object?> ReadAsync(ResultPages pages, int from, int count)
    {
        object? last = null;
        var received = 0;
        await foreach (var row in pages.ScanAsync(from, from + count, CancellationToken.None))
        {
            last = row[0];
            received++;
        }

        await Assert.That(received).IsEqualTo(count);
        return last;
    }

    /// <summary>Adds rows until they are all stored or refused.</summary>
    /// <param name="pages">Destination.</param>
    /// <param name="count">Rows to add.</param>
    /// <returns>Stored rows.</returns>
    private static int Fill(ResultPages pages, int count)
    {
        var index = 0;
        while (index < count && pages.Add([index, Text(index)]))
        {
            index++;
        }

        pages.Complete();
        return index;
    }

    /// <summary>Creates text that identifies a row.</summary>
    /// <param name="index">Row.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(int index) => $"row {index}";
}
