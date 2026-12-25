// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Identities of the sections that features open by name.</summary>
internal static class SectionIds
{
    /// <summary>Rows of a table.</summary>
    internal const string Data = "data";

    /// <summary>Columns, keys and other parts of a table.</summary>
    internal const string Structure = "structure";

    /// <summary>Values and distribution of every column.</summary>
    internal const string Profile = "profile";

    /// <summary>Tables that refer to a table and that it refers to.</summary>
    internal const string Relations = "relations";

    /// <summary>SQL that creates a table.</summary>
    internal const string Definition = "definition";

    /// <summary>Size, health and activity of a source.</summary>
    internal const string Overview = "overview";
}
