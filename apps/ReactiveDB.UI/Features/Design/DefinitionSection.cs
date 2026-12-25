// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.State.Code.Formatting;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Shows the statement that creates a table or view.</summary>
internal sealed class DefinitionSection : ISection
{
    /// <summary>Space around the content.</summary>
    private const double ViewMargin = 16;

    /// <summary>The page.</summary>
    private readonly SectionContext _context;

    /// <summary>Reads the definition.</summary>
    private readonly LoadPanel<TableModel> _panel;

    /// <summary>Shows the definition.</summary>
    private readonly DefinitionView _definition;

    /// <summary>Initializes a new instance of the <see cref="DefinitionSection"/> class.</summary>
    /// <param name="context">Page.</param>
    private DefinitionSection(SectionContext context)
    {
        _context = context;
        var (shell, session, item) = (context.Shell, context.Session, context.Item!);
        Control[] change = item.Kind is CatalogKind.View && DesignAccess.Reason(session, item) is null
            ? [Build.Action("Change query…", "Change the query of the view", () => _ = shell.Commands.RunAsync(ObjectCommands.Change, new(shell, session, item)))]
            : [];
        _definition = DefinitionView.Create(shell.Work.Report, shell.OpenEditor is { } open ? sql => open(session, sql, item.Name) : null, change);
        _definition.Margin = new(ViewMargin);
        _panel = new("Reading the definition…", (_, token) => session.DescribeAsync(item, token).AsTask(), ShowText, shell.Work.Report);
    }

    /// <inheritdoc/>
    public Control View => _panel.View;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => _panel.DisposeAsync();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _panel.Focus(_definition.FocusText);

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        if (isVisible)
        {
            _ = _panel.LoadAsync();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Key.F5 || modifiers != KeyModifiers.None)
        {
            return false;
        }

        _ = _panel.LoadAsync();
        return true;
    }

    /// <summary>Creates the section.</summary>
    /// <param name="context">Page.</param>
    /// <returns>The section.</returns>
    internal static DefinitionSection Create(SectionContext context) => new(context);

    /// <summary>Shows a stored definition.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>The view.</returns>
    private DefinitionView ShowText(TableModel table)
    {
        _definition.Text = Arrange(table);
        return _definition;
    }

    /// <summary>Writes a definition over several lines when the source keeps it in one.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>The statement, or a remark.</returns>
    private string Arrange(TableModel table)
    {
        if (table.Definition is not { } definition)
        {
            return Write(table);
        }

        var session = _context.Session;
        var isLine = session is NativeSession || (table.Item.Kind is CatalogKind.View && !definition.AsSpan().Trim().Contains('\n'));
        return isLine ? SqlFormatter.Format(CodeSyntax.For(session), definition) : definition;
    }

    /// <summary>Writes a definition for a source that keeps none.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>The statement, or a remark.</returns>
    private string Write(TableModel table)
    {
        try
        {
            return _context.Session.Dialect.Script(_context.Session.Dialect.Create(table));
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            return $"-- {State.ErrorText.For(error)}";
        }
    }
}
