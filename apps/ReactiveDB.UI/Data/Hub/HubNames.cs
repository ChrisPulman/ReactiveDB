// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>Suggests and checks the names of combined tables.</summary>
internal static class HubNames
{
    /// <summary>Suggests a short name that needs no quotes and is not used yet.</summary>
    /// <param name="source">Source of the table.</param>
    /// <param name="item">Table.</param>
    /// <param name="used">Names in use, compared without regard to case.</param>
    /// <returns>A free name.</returns>
    internal static string Suggest(IDataSession source, CatalogItem item, IReadOnlySet<string> used)
    {
        var name = Simple(item.Name, source is FileSession);
        if (IsFree(name, used))
        {
            return name;
        }

        var longer = $"{Simple(source.Name, true)}_{name}";
        var candidate = longer;
        for (var number = 2; !IsFree(candidate, used); number++)
        {
            candidate = $"{longer}_{number.ToString(CultureInfo.InvariantCulture)}";
        }

        return candidate;
    }

    /// <summary>Explains why a name cannot be used.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The problem, or null.</returns>
    internal static string? Problem(string name) => NativeAttachments.Problem(name) ?? (IsWord(name) ? $"'{name}' is a word of SQL. Choose another name." : null);

    /// <summary>Reports whether a name can be used and is not taken.</summary>
    /// <param name="name">Name.</param>
    /// <param name="used">Names in use.</param>
    /// <returns>Whether the name is free.</returns>
    private static bool IsFree(string name, IReadOnlySet<string> used) => Problem(name) is null && !used.Contains(name);

    /// <summary>Reports whether SQL gives a name a meaning.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether it needs quotes.</returns>
    private static bool IsWord(string name) => Schema.NativeNames.Column(name) != name;

    /// <summary>Converts a name to letters, digits and underscores.</summary>
    /// <param name="name">Name.</param>
    /// <param name="isFile">Whether it can end with a file extension.</param>
    /// <returns>A name that needs no quotes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Simple(string name, bool isFile) => SqlName.Simple(isFile ? Path.GetFileNameWithoutExtension(name) : name, "data").Trim('_');
}
