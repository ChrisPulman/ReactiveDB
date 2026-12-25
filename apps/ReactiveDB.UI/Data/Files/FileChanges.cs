// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files;

/// <summary>What happened to the files of a source since they were listed.</summary>
/// <param name="Added">New files and tables.</param>
/// <param name="Removed">Files and tables that are gone.</param>
/// <param name="Changed">Files and tables with other contents.</param>
internal sealed record FileChanges(int Added, int Removed, int Changed)
{
    /// <summary>Gets the result of a check that found no difference.</summary>
    internal static FileChanges None { get; } = new(0, 0, 0);

    /// <summary>Gets a value indicating whether nothing happened.</summary>
    internal bool IsEmpty => Added + Removed + Changed == 0;

    /// <summary>Gets one short sentence, such as "2 new files, 1 changed file.".</summary>
    internal string Text
    {
        get
        {
            var parts = new List<string>();
            Add(Added, "new file");
            Add(Changed, "changed file");
            Add(Removed, "removed file");
            return $"{string.Join(", ", parts)}.";

            void Add(int count, string thing)
            {
                if (count != 0)
                {
                    parts.Add(StatusText.Count(count, thing));
                }
            }
        }
    }
}
