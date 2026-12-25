// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Hub;

/// <summary>One SELECT of a statement, with the relations that it reads.</summary>
/// <param name="opener">Word before the parenthesis around it, or an empty string.</param>
internal sealed class HubScope(string opener)
{
    /// <summary>Gets the word before the parenthesis.</summary>
    internal string Opener { get; } = opener;

    /// <summary>Gets or sets a value indicating whether the columns are listed. Without a list, all of them are returned.</summary>
    internal bool HasSelect { get; set; }

    /// <summary>Gets or sets a value indicating whether <c>*</c> returns all columns of every relation.</summary>
    internal bool HasStar { get; set; }

    /// <summary>Gets or sets a value indicating whether the list of relations is being read.</summary>
    internal bool IsInFrom { get; set; }

    /// <summary>Gets or sets a value indicating whether a relation follows.</summary>
    internal bool ExpectsRelation { get; set; }

    /// <summary>Gets or sets the number of relations.</summary>
    internal int Relations { get; set; }

    /// <summary>Gets or sets the first token of the conditions, or -1 when there are none.</summary>
    internal int ConditionStart { get; set; } = -1;

    /// <summary>Gets or sets the token after the conditions, or -1 while they are being read.</summary>
    internal int ConditionEnd { get; set; } = -1;

    /// <summary>Ends the relations and conditions.</summary>
    /// <param name="token">Token after them.</param>
    internal void End(int token)
    {
        IsInFrom = false;
        if (ConditionStart >= 0 && ConditionEnd < 0)
        {
            ConditionEnd = token;
        }
    }
}
