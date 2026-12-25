// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Stands for the default of a column, which the source fills in when a change is stored.</summary>
internal sealed class DefaultValue
{
    /// <summary>Initializes a new instance of the <see cref="DefaultValue"/> class.</summary>
    private DefaultValue()
    {
    }

    /// <summary>Gets the only instance, so that it can be compared by reference.</summary>
    internal static DefaultValue Instance { get; } = new();

    /// <inheritdoc/>
    public override string ToString() => "DEFAULT";
}
