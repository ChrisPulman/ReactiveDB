// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Features.Design;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Registers the pages and commands that change the structure of databases.</summary>
internal static class DesignFeature
{
    /// <summary>Position of the structure section.</summary>
    private const int StructureOrder = 20;

    /// <summary>Position of the definition.</summary>
    private const int DefinitionOrder = 50;

    /// <summary>Registers the sections and commands.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Register(AppShell shell)
    {
        shell.TableSections.Add(new(SectionIds.Structure, "Structure", StructureOrder, static target => target is { Relation: not null, Session.Catalog: not null }, StructureSection.Create));
        shell.TableSections.Add(new(SectionIds.Definition, "Definition", DefinitionOrder, static target => target is { Relation: not null, Session.Catalog: not null }, DefinitionSection.Create));
        new NewTableCommands().Register(shell);
        ObjectCommands.Register(shell);
    }
}
