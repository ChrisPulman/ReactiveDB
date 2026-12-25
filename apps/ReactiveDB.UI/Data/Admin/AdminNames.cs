// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Column titles that actions read from the rows of a list.</summary>
internal static class AdminNames
{
    /// <summary>Schema or database that contains a table.</summary>
    internal const string Schema = "Schema";

    /// <summary>Name of a database of a server.</summary>
    internal const string Database = "Database";

    /// <summary>Whether the connection to a server is encrypted.</summary>
    internal const string Encryption = "This connection";

    /// <summary>Name of a table.</summary>
    internal const string Table = "Table";

    /// <summary>Name of an index.</summary>
    internal const string Index = "Index";

    /// <summary>Indexed columns.</summary>
    internal const string Columns = "Columns";

    /// <summary>Name of a column.</summary>
    internal const string Column = "Column";

    /// <summary>Number of rows.</summary>
    internal const string Rows = "Rows";

    /// <summary>Size in bytes.</summary>
    internal const string Size = "Size";

    /// <summary>Name of something else, such as a setting or a database.</summary>
    internal const string Name = "Name";

    /// <summary>Value of a setting.</summary>
    internal const string Value = "Value";

    /// <summary>Value of a setting that was never changed.</summary>
    internal const string Default = "Default";

    /// <summary>Plain explanation.</summary>
    internal const string Description = "Description";

    /// <summary>SQL that creates something.</summary>
    internal const string Definition = "Definition";

    /// <summary>Kind of an entry.</summary>
    internal const string Kind = "Kind";

    /// <summary>Number of a committed state.</summary>
    internal const string Version = "Version";

    /// <summary>Time of a save.</summary>
    internal const string Saved = "Saved";

    /// <summary>Complete path of a file.</summary>
    internal const string Path = "Path";

    /// <summary>Identity of a session on a server.</summary>
    internal const string Session = "Session";

    /// <summary>Statement that a session runs.</summary>
    internal const string Statement = "Statement";

    /// <summary>Name of an account.</summary>
    internal const string User = "User";

    /// <summary>Computer that an account or session comes from.</summary>
    internal const string Host = "Host";

    /// <summary>Time that a statement has been running. A session without a running statement has none.</summary>
    internal const string Duration = "Duration";

    /// <summary>What a session is doing.</summary>
    internal const string State = "State";

    /// <summary>Session that holds what another one waits for.</summary>
    internal const string BlockedBy = "Blocked by";

    /// <summary>Why something is reported.</summary>
    internal const string Reason = "Reason";

    /// <summary>Rights of an account.</summary>
    internal const string Rights = "Rights";

    /// <summary>Account that something belongs to.</summary>
    internal const string Owner = "Owner";

    /// <summary>Whether an account may give its rights to others.</summary>
    internal const string MayPassOn = "May pass on";

    /// <summary>Whether rights are refused, also when a role gives them.</summary>
    internal const string Denied = "Refused";

    /// <summary>Account that gave rights.</summary>
    internal const string GivenBy = "Given by";

    /// <summary>Kind of rights that every table gets when its owner creates it in a schema.</summary>
    internal const string NewTables = "New tables in schema";

    /// <summary>Kind of rights that every sequence gets when its owner creates it in a schema.</summary>
    internal const string NewSequences = "New sequences in schema";

    /// <summary>Title of what an index was created by.</summary>
    internal const string Origin = "Created by";

    /// <summary>Origin of an index that was created on its own and can be removed on its own.</summary>
    internal const string OwnIndex = "CREATE INDEX";

    /// <summary>Gets the columns whose text is often longer than a grid cell.</summary>
    internal static string[] Details { get; } = [Statement, Description, Definition, Reason, Rights];
}
