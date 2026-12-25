// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests changes of tables in an attached database file, where the engine supports fewer changes.</summary>
public sealed class AttachedTests
{
    /// <summary>Name of the attached database.</summary>
    private const string Attached = "old";

    /// <summary>Name of the table.</summary>
    private const string Table = "visits";

    /// <summary>Type of the changed column.</summary>
    private const string Number = "INTEGER";

    /// <summary>Verifies that supported changes run, and that others name the way that works.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesChange() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, $"ATTACH ':memory:' AS {Attached}; CREATE TABLE {Attached}.main.{Table}(id INTEGER PRIMARY KEY, x INTEGER);");
        var item = new CatalogItem(CatalogKind.Table, Table, DesignWindow.Schema, null, Attached);
        var stored = await session.DescribeAsync(item, CancellationToken.None);
        var requested = stored with { Columns = [.. stored.Columns, new("y", Number)], Checks = [new(null, "x > 0")] };
        await DesignRun.RunAsync(session, DesignSteps.Write(session.Dialect, stored, requested, []), null, CancellationToken.None);
        stored = await session.DescribeAsync(item, CancellationToken.None);
        await Assert.That(DesignWindow.Columns(stored)).IsEqualTo("id, x, y");
        await Assert.That(stored.Checks.Count).IsEqualTo(1);
        await Assert.That(() => DesignSteps.Write(session.Dialect, stored, DesignEdits.SetPrimary(stored, 1, true, session.Dialect), []))
            .Throws<ArgumentException>()
            .WithMessageContaining($"Open {Attached} on its own");

        foreach (var id in (string[])["new-index", "new-sequence", "new-function", "word-search-index"])
        {
            var command = view.Shell.Commands.Find(id)!;
            await Assert.That(command.IsReady(new(view.Shell, session, item))).IsFalse().Because(id);
        }

        // The palette offers what works with the selected table, and explains what needs another selection.
        var entries = view.Shell.Commands.Entries(new(view.Shell, session, item));
        await Assert.That(entries.Exists(static entry => entry.Title == "New view…")).IsTrue();
        await Assert.That(entries.Exists(static entry => entry.Title == "New sequence…")).IsFalse();
        await Assert.That(PartText.Supports(session.Dialect, item, DesignPart.Indexes)).IsFalse();
        await Assert.That(PartText.Supports(session.Dialect, item with { Database = null }, DesignPart.Indexes)).IsTrue();
    });
}
