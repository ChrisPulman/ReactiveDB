// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Menus that offer a command. The command palette lists every command.</summary>
[Flags]
internal enum CommandPlaces
{
    /// <summary>Only the command palette.</summary>
    None = 0,

    /// <summary>The New menu of the toolbar.</summary>
    NewMenu = 1 << 0,

    /// <summary>The Open menu of the toolbar.</summary>
    OpenMenu = 1 << 1,

    /// <summary>The Tools menu of the toolbar.</summary>
    ToolsMenu = 1 << 2,

    /// <summary>The Database menu of the toolbar and the context menu of a source.</summary>
    SourceMenu = 1 << 3,

    /// <summary>The context menu of an attached database.</summary>
    DatabaseMenu = 1 << 4,

    /// <summary>The context menu of a schema.</summary>
    SchemaMenu = 1 << 5,

    /// <summary>The context menu of a folder. <see cref="Data.CatalogItem.Contents"/> tells what it holds.</summary>
    FolderMenu = 1 << 6,

    /// <summary>The context menu of a table or view.</summary>
    RelationMenu = 1 << 7,

    /// <summary>The context menu of a column.</summary>
    ColumnMenu = 1 << 8,

    /// <summary>The context menu of a function, procedure or macro.</summary>
    RoutineMenu = 1 << 9,

    /// <summary>The context menu of a key, reference, check, index, trigger, sequence or link operation.</summary>
    ObjectMenu = 1 << 10,

    /// <summary>The context menu of a page tab.</summary>
    PageMenu = 1 << 11,

    /// <summary>Runs when an explorer entry is opened with Enter or a double-click. The first command that applies wins.</summary>
    Activate = 1 << 12,

    /// <summary>Runs after a source was opened by the user. The first command that applies wins.</summary>
    Opened = 1 << 13,

    /// <summary>The menu of the actions above a SQL editor.</summary>
    EditorMenu = 1 << 14,

    /// <summary>The context menu of every catalog entry, but not of a source.</summary>
    EntryMenus = DatabaseMenu | SchemaMenu | FolderMenu | RelationMenu | ColumnMenu | RoutineMenu | ObjectMenu,
}
