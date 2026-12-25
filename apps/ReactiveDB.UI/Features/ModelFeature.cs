// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Model;

namespace ReactiveDB.UI.Features;

/// <summary>Shows how tables are related and writes their definitions for people and programs.</summary>
internal static class ModelFeature
{
    /// <summary>Command that shows a diagram.</summary>
    internal const string ShowDiagram = "show-diagram";

    /// <summary>Command that writes a script.</summary>
    internal const string Script = "script";

    /// <summary>Command that writes a data dictionary.</summary>
    internal const string Dictionary = "data-dictionary";

    /// <summary>Command that copies C#.</summary>
    internal const string CopyCSharp = "copy-csharp";

    /// <summary>Command that adds sample data.</summary>
    internal const string Fill = "fill-table";

    /// <summary>Command that lists dependents.</summary>
    internal const string Uses = "what-uses-this";

    /// <summary>Menus of sources and the entries that contain or are tables.</summary>
    private const CommandPlaces EntryPlaces = CommandPlaces.SourceMenu | CommandPlaces.DatabaseMenu | CommandPlaces.SchemaMenu | CommandPlaces.RelationMenu;

    /// <summary>Position of the Relations section on a table page.</summary>
    private const int RelationsOrder = 40;

    /// <summary>Registers the commands and sections.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var memories = new DiagramMemories();
        shell.TableSections.Add(new(
            SectionIds.Relations,
            "Relations",
            RelationsOrder,
            static target => HasRelations(target.Session) && target.Item is { Kind: CatalogKind.Table },
            context => new DiagramSection(DiagramPane.Create(new(context.Shell, context.Session, context.Item, memories.Of(context.Session))))));
        shell.Commands.Register(
            new AppCommand(ShowDiagram, "Show diagram", CommandGroup.Analyze, target => Show(target, memories))
            {
                TitleFor = static target => target.Relation is null ? "Show diagram" : "Show diagram of relations",
                Tip = "Draw the tables and the relations between them",
                NeedsSource = true,
                Accepts = HasRelations,
                Applies = static target => IsScope(target.Item) && target.Item is not { Kind: CatalogKind.View },
                Places = EntryPlaces,
                Roles = StartRoles.Design,
            });
        RegisterTools(shell);
        shell.Commands.AddShortcuts(
            new(CommandGroup.Analyze, "Arrow keys", "In a diagram: go to the next table"),
            new(CommandGroup.Analyze, "Shift+Arrow keys", "In a diagram: move the table"),
            new(CommandGroup.Analyze, "Ctrl+Arrow keys", "In a diagram: move the view"),
            new(CommandGroup.Analyze, "+, -, 0, Home", "In a diagram: larger, smaller, original size, whole diagram"));
    }

    /// <summary>Registers the commands that write or fill tables.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterTools(AppShell shell) => shell.Commands.Register(
        new AppCommand(Script, "Script as SQL…", CommandGroup.Transfer, ScriptForm.ShowAsync)
        {
            Tip = "Write the statements that create a database, schema or table again, for this or another product",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Applies = static target => IsScope(target.Item),
            Places = EntryPlaces,
            Roles = StartRoles.Design,
        },
        new AppCommand(Dictionary, "Describe tables…", CommandGroup.Transfer, DictionaryForm.ShowAsync)
        {
            Tip = "Write a data dictionary as a web page or Markdown",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null,
            Applies = static target => IsScope(target.Item),
            Places = EntryPlaces,
            Roles = StartRoles.Design,
        },
        new AppCommand(CopyCSharp, "Copy as C#", CommandGroup.Names, CSharpActions.CopyAsync)
        {
            Tip = "Copy a record with a typed query, an insert and a subscription to changes",
            NeedsSource = true,
            Accepts = HasRelations,
            Applies = static target => target.Relation is not null || (target.Item is null && target.Offer is { Sql.Length: > 0, Parameters: null }),
            Places = CommandPlaces.RelationMenu | CommandPlaces.PageMenu,
        },
        new AppCommand(Fill, "Fill with sample data…", CommandGroup.Rows, SampleForm.ShowAsync)
        {
            Tip = "Add invented rows that fit the columns, keys and conditions of the table",
            NeedsSource = true,
            Accepts = static session => session.Catalog is not null && session.CanImport,
            Applies = static target => target.Relation is { Kind: CatalogKind.Table, IsReadOnly: false },
            Places = CommandPlaces.RelationMenu,
        },
        new AppCommand(Uses, "What uses this?", CommandGroup.Analyze, DependentsView.ShowAsync)
        {
            Tip = "List the views, relations and functions that need this entry",
            NeedsSource = true,
            Accepts = HasRelations,
            Applies = static target => target.Item is { Kind: CatalogKind.Table or CatalogKind.View or CatalogKind.Column or CatalogKind.Sequence or CatalogKind.Routine },
            Places = CommandPlaces.RelationMenu | CommandPlaces.ColumnMenu | CommandPlaces.RoutineMenu | CommandPlaces.ObjectMenu,
        });

    /// <summary>Reports whether a source can have keys, relations and views, which data files do not have.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether its tables can depend on each other.</returns>
    private static bool HasRelations(IDataSession? session) => session is { Catalog: not null } and not FileSession;

    /// <summary>Reports whether an entry is a table or contains tables.</summary>
    /// <param name="item">Entry, or null for a source.</param>
    /// <returns>Whether it can be described.</returns>
    private static bool IsScope(CatalogItem? item) =>
        item is null or { Kind: CatalogKind.Source or CatalogKind.Database or CatalogKind.Schema or CatalogKind.Table or CatalogKind.View };

    /// <summary>Shows the diagram of a source or schema, or the relations of a table.</summary>
    /// <param name="target">Source and entry.</param>
    /// <param name="memories">Earlier diagrams.</param>
    private static void Show(CommandTarget target, DiagramMemories memories)
    {
        if (target.Relation is { } table)
        {
            _ = target.Shell.OpenTable(target.Source, table, SectionIds.Relations);
            return;
        }

        var item = target.Item is { Kind: CatalogKind.Schema or CatalogKind.Database } ? target.Item : null;
        var subject = new DiagramSubject(target.Shell, target.Source, item, memories.Of(target.Source));
        _ = target.Shell.Pages.Open(subject.Key, () => new DiagramPage(subject), subject.Session);
    }
}
