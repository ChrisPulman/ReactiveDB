// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Admin;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Views.Admin;

/// <summary>Checks when administration lists are read again and what happens to reads that are no longer needed.</summary>
public sealed class ReportSectionTests
{
    /// <summary>Name of the database file.</summary>
    private const string Shop = "shop.dbrx";

    /// <summary>Statement that adds a version.</summary>
    private const string Insert = "INSERT INTO items VALUES (@id, 'plum')";

    /// <summary>Identity of an additional section.</summary>
    private const string Probe = "probe";

    /// <summary>Title of the section and list of the examples.</summary>
    private const string ProbeTitle = "Probe";

    /// <summary>Message of a read that was stopped.</summary>
    private const string Interrupted = "interrupted";

    /// <summary>Reads that prove that a timer runs.</summary>
    private const int SeveralReads = 5;

    /// <summary>Time between the reads of the examples.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(20);

    /// <summary>A list shows what other work changed, whether it is visible, behind another section or behind another page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsFollowOtherWork()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeVersions.VersionsReport);
            var count = lists.Rows.Count;
            count++;
            await ChangeAsync(shell, session, count);
            await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == count);

            _ = shell.OpenSource(session, SectionIds.Overview);
            count++;
            await ChangeAsync(shell, session, count);
            await Assert.That((await AdminPage.OpenAsync(view, session, AdminSections.Versions)).Rows.Count).IsEqualTo(count);

            var other = await AdminPage.CreateAsync(shell, directory.File("other.dbrx"));
            var page = shell.Pages.Current!;
            _ = shell.OpenSource(other, SectionIds.Overview);
            count++;
            await ChangeAsync(shell, session, count);
            shell.Pages.Activate(page);
            await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == count);
        });
    }

    /// <summary>The command 'Overview' returns to the overview when the page of the source shows another section.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverviewCommandShowsTheOverview()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            _ = await AdminPage.OpenAsync(view, session, AdminSections.Settings);
            await view.Shell.Commands.RunAsync("open-source", new(view.Shell, session));
            await Assert.That((view.Shell.Pages.Current as SectionPage)?.CurrentId).IsEqualTo(SectionIds.Overview);
        });
    }

    /// <summary>Work that ends before the interface has shown its start still updates a list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShortWorkIsNoticed()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var reads = 0;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            AddProbe(shell, context => ReportSection.Create(context, [new(Probe, ProbeTitle, "Counts its reads.", (_, _) =>
            {
                _ = Interlocked.Increment(ref reads);
                return Task.FromResult(new AdminTable([], []));
            })]));
            var lists = (ReportSection)shell.OpenSource(session, Probe)!.Current!;
            await Interface.UntilAsync(() => !lists.IsLoading && Volatile.Read(ref reads) == 1);
            using var item = new WorkItem(new("Short work", session));
            shell.Work.Items.Value = [item];
            shell.Work.Items.Value = [];
            await Interface.UntilAsync(() => Volatile.Read(ref reads) > 1);
        });
    }

    /// <summary>A list that refreshes itself rests while another page covers it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HiddenListsRest()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var reads = new ConcurrentDictionary<IDataSession, int>();
            var first = await AdminPage.CreateAsync(shell, directory.File(Shop));
            var second = await AdminPage.CreateAsync(shell, directory.File("other.dbrx"));
            AddProbe(shell, context => ReportSection.Create(context, [new(Probe, ProbeTitle, "Counts its reads.", (_, _) =>
            {
                _ = reads.AddOrUpdate(context.Session, 1, static (_, count) => count + 1);
                return Task.FromResult(new AdminTable([], []));
            }) { Every = Interval }]));
            _ = shell.OpenSource(first, Probe);
            await Interface.UntilAsync(() => reads.GetValueOrDefault(first) > SeveralReads);
            _ = shell.OpenSource(second, Probe);
            var before = reads[first];
            await Interface.UntilAsync(() => reads.GetValueOrDefault(second) > SeveralReads);
            await Assert.That(reads[first]).IsLessThanOrEqualTo(before + 1);
        });
    }

    /// <summary>Selected cells and the visible part of a list stay when the list is read again, also when the rows have other places then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedCellsStayWhenRowsAreReadAgain()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            const int count = 200;
            const int first = 2;
            const int last = 4;
            const int middle = 100;
            var shell = view.Shell;
            var added = 0;
            var reads = 0;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            AddProbe(shell, context => ReportSection.Create(context, [new(Probe, ProbeTitle, "Has many rows.", (_, _) =>
            {
                _ = Interlocked.Increment(ref reads);
                return Task.FromResult(new AdminTable([new("Id"), new("Name")], Rows(Volatile.Read(ref added), count)));
            })]));
            var lists = await AdminPage.OpenAsync(view, session, Probe);
            view.UpdateLayout();
            var grid = lists.Grid;
            grid.Select(first, 0);
            Interface.Focus(grid);
            for (var row = first; row < last; row++)
            {
                Interface.Press(view, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            }

            Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            var selected = new GridRange(first, 0, last, 1);
            await Assert.That(grid.Range).IsEqualTo(selected);
            grid.Offset = grid.Offset.WithY(grid.RowHeight * middle);
            var offset = grid.Offset;
            await ReadAgainAsync();
            await Assert.That(grid.Range).IsEqualTo(selected);
            await Assert.That(grid.Offset).IsEqualTo(offset);

            // A new first row moves all others.
            Volatile.Write(ref added, 1);
            await ReadAgainAsync();
            await Assert.That(lists.Rows.Count).IsEqualTo(count + 1);
            await Assert.That(grid.Range).IsEqualTo(new(first + 1, 0, last + 1, 1));
            await Assert.That(grid.Offset).IsEqualTo(offset);

            Task ReadAgainAsync()
            {
                var before = Volatile.Read(ref reads);
                lists.Refresh();
                return Interface.UntilAsync(() => Volatile.Read(ref reads) > before && !lists.IsLoading);
            }
        });
    }

    /// <summary>A list of subjects that the user has opened stays open while the subjects are read again, and the rows belong to the chosen one.</summary>
    /// <param name="isOffered">Whether the chosen subject still exists after the read.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OpenSubjectsStay(bool isOffered)
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            const string start = "first";
            const string last = "third";
            const string subjects = "Subject";
            var arrived = Task.FromResult<IReadOnlyList<FormChoice>>(FormChoice.From(start, "second", last));
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            AddProbe(view.Shell, context => ReportSection.Create(context, [new(Probe, ProbeTitle, "Depends on a subject.", static (subject, _) =>
                Task.FromResult(new AdminTable([new(subjects)], [[subject]]))) { ChoiceName = subjects, Choices = _ => Volatile.Read(ref arrived) }]));
            var lists = await AdminPage.OpenAsync(view, session, Probe);
            await Interface.UntilAsync(() => !lists.IsLoading && Shows(start));
            var gate = new TaskCompletionSource<IReadOnlyList<FormChoice>>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref arrived, gate.Task);
            lists.Refresh();
            var box = Interface.Find<ComboBox>(lists.View, static box => AutomationProperties.GetName(box) == subjects);
            Interface.Focus(box);
            Interface.Press(view, PhysicalKey.F4);
            Interface.Press(view, PhysicalKey.ArrowDown);
            gate.SetResult(isOffered ? FormChoice.From("new", start, "second", last) : FormChoice.From("new", start));
            await Interface.UntilAsync(() => !lists.IsLoading);
            await Assert.That(box.IsDropDownOpen).IsTrue();
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => !lists.IsLoading && Shows(isOffered ? last : "new"));
            await Assert.That(box.SelectedItem?.ToString()).IsEqualTo(isOffered ? last : "new");
            await Assert.That(FocusFinder.IsWithin(box)).IsTrue();

            bool Shows(string subject) => lists.Rows.Count == 1 && Equals(lists.Rows[0].Values[0], subject);
        });
    }

    /// <summary>A read that another list replaced can end with any error, which nobody needs to see.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacedReadsEndQuietly()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            AddProbe(shell, static context => OverviewSection.Create(context, new([new("Slow", ReadInterruptedAsync)], new Dictionary<string, IReadOnlyList<AdminReport>>(), [])));
            var overview = (OverviewSection)shell.OpenSource(session, Probe)!.Current!;
            var replaced = overview.Loading;
            overview.Refresh();
            await replaced;
            await Assert.That(AdminPage.TextOf(overview.View)).DoesNotContain(Interrupted);
        });
    }

    /// <summary>Waits until it is canceled and reports that in its own way, as SQLite does.</summary>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Nothing.</returns>
    /// <exception cref="InvalidOperationException">The read was canceled.</exception>
    private static async Task<OverviewContent> ReadInterruptedAsync(CancellationToken cancellationToken)
    {
        var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = cancellationToken.Register(end.SetResult);
        await end.Task;
        throw new InvalidOperationException(Interrupted);
    }

    /// <summary>Creates the rows of an example.</summary>
    /// <param name="added">Rows that came before the others since the first read.</param>
    /// <param name="count">Other rows.</param>
    /// <returns>The rows.</returns>
    private static object?[][] Rows(int added, int count)
    {
        var rows = new object?[added + count][];
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = [row < added ? "new" : $"row {row - added}", "name"];
        }

        return rows;
    }

    /// <summary>Adds a section to every source.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="create">Creates the section.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void AddProbe(AppShell shell, Func<SectionContext, ISection> create) => shell.SourceSections.Add(new(
        Probe,
        ProbeTitle,
        int.MaxValue,
        static target => target.Session is not null,
        create));

    /// <summary>Adds a version while the source is reserved, as every command does.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="id">Key of the new row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ChangeAsync(AppShell shell, IDataSession session, int id)
    {
        var sql = Insert.Replace("@id", id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        await Assert.That(await AdminWork.ExecuteAsync(shell, session, "Adding a row", [sql], "Added.")).IsTrue();
    }
}
