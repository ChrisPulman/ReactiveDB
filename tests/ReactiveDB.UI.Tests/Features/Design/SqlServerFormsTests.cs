// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Data.SqlClient;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.State.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Uses the forms for columns and routines on SQL Server, where a formula decides the type of its column and a routine changes in place.</summary>
public sealed class SqlServerFormsTests
{
    /// <summary>Label of the formula.</summary>
    private const string Formula = "Formula";

    /// <summary>Label of the type.</summary>
    private const string Type = "Type";

    /// <summary>Verifies that no type is asked for a computed column, and that the server decides it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormulaDecidesTheType() => Interface.RunAsync(static async view =>
    {
        const int columns = 3;
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync("CREATE TABLE parts (id INT PRIMARY KEY, price DECIMAL(9,2), total AS (price * 2)); INSERT INTO parts VALUES (1, 4)", CancellationToken.None);
        await DesignWindow.AddAsync(view, session);
        var designer = await DesignWindow.OpenStructureAsync(view, session, "parts", scope.Schema);
        await Interface.UntilAsync(() => Rows(designer).Count == columns);
        await Assert.That(Rows(designer).FindAll(static row => Interface.Find<ComboBox>(row).IsEnabled).Count).IsEqualTo(columns - 1);

        designer.Open(new(DesignPart.Columns, 1));
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(HasLabel(dialog, Type)).IsTrue();
        FormKeys.Enter(view, Formula, "id * 1.5");
        await Interface.UntilAsync(() => !HasLabel(dialog, Type));
        await Assert.That(DesignWindow.Texts(dialog)).Contains("It also decides the type.");
        await Assert.That(string.Join('\n', LayoutCheck.Problems(dialog))).IsEmpty();
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);

        designer.Open(new(DesignPart.Columns, columns - 1));
        dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(HasLabel(dialog, Type)).IsFalse();
        FormKeys.Enter(view, Formula, "CAST(id AS BIGINT) * 7");
        await DesignWindow.AcceptAsync(view, "Apply");
        await Assert.That(designer.Design.Current.Columns[^1].Type).IsEmpty();
        var steps = await DesignSource.RunAsync(session, designer.Design);
        await Assert.That(Array.Exists([.. steps], static step => step.LosesData)).IsFalse();
        await Assert.That((await DesignWindow.DescribeAsync(session, "parts", scope.Schema)).Columns[^1]).IsEqualTo(designer.Design.Current.Columns[^1] with
        {
            Type = "bigint",
            Computed = "CONVERT([bigint],[id])*(7)",
        });
        await Assert.That(await SessionReader.TextAsync(session, "SELECT total FROM parts")).IsEqualTo("7");
    });

    /// <summary>Verifies that a changed statement has to keep the name of its function, because another name would create a second function.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedFunctionKeepsItsName() => Interface.RunAsync(static async view =>
    {
        const string name = "add ] tax";
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        var session = await scope.AnotherAsync();
        _ = await session.ExecuteAsync("CREATE FUNCTION dbo.[add ]] tax](@price INT) RETURNS INT AS BEGIN RETURN @price * 2 END", CancellationToken.None);
        await DesignWindow.AddAsync(view, session);
        await DesignWindow.RunAsync(view, "change-entry", session, new(CatalogKind.Routine, name, scope.Schema));
        var dialog = await DesignWindow.DialogAsync(view);
        var statement = Interface.Find<TextBox>(dialog, static box => AutomationProperties.GetName(box) == "Statement");
        var stored = statement.Text!;
        statement.Text = stored.Replace("[add ]] tax]", "added", StringComparison.Ordinal);
        Interface.Click(dialog, "Change function");
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains($"The statement has to keep the name {name}. Use Rename to change it.", StringComparison.Ordinal));
        statement.Text = stored.Replace("* 2", "* 3", StringComparison.Ordinal);
        await DesignWindow.AcceptAsync(view, "Change function");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT dbo.[add ]] tax](4)")).IsEqualTo("12");
    });

    /// <summary>Verifies that nothing offers to delete the schema that every database has.</summary>
    /// <param name="name">Schema.</param>
    /// <param name="isOffered">Whether it can be deleted.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("dbo", false)]
    [Arguments("sales", true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OnlyOtherSchemasCanBeDeleted(string name, bool isOffered) => Interface.RunAsync(async view =>
    {
        var settings = new SqlConnectionStringBuilder { DataSource = "localhost" };
        await using var session = new ProviderSession(ProviderDialect.SqlServer, settings.ConnectionString, "shop", string.Empty);
        var command = view.Shell.Commands.Find(CommandIds.Drop)!;
        await Assert.That(command.Applies(new(view.Shell, session, new(CatalogKind.Schema, name, name)))).IsEqualTo(isOffered);
    });

    /// <summary>Lists the rows of the columns.</summary>
    /// <param name="root">Designer.</param>
    /// <returns>One row for each column.</returns>
    private static List<DesignColumnRow> Rows(Control root)
    {
        var rows = new List<DesignColumnRow>();
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is DesignColumnRow row)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>Reports whether a question is visible.</summary>
    /// <param name="root">Dialog.</param>
    /// <param name="label">Its label.</param>
    /// <returns>Whether one of the visible texts is the label.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasLabel(Control root, string label) =>
        Array.Exists(DesignWindow.Texts(root).Split('\n'), text => text == label || text.StartsWith($"{label} (", StringComparison.Ordinal));
}
