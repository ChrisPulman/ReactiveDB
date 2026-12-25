// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Writes the statements for accounts and rights of SQL Server. A login signs in to the server, and a user or a role has rights in one database.</summary>
internal static class SqlServerAccess
{
    /// <summary>User that owns a database. The server refuses to change its rights.</summary>
    internal const string Owner = "dbo";

    /// <summary>Right that includes every other one.</summary>
    private const string Everything = "CONTROL";

    /// <summary>Kinds whose name is also the word in the statement. Tables, views and routines are objects.</summary>
    private static readonly string[] Securables = ["Database", "Schema", "Type", "Role", "User", "Application role"];

    /// <summary>Writes the statement that creates an account.</summary>
    /// <param name="account">New account.</param>
    /// <param name="password">Text to write in place of the password.</param>
    /// <returns>The script. It leaves nothing behind when a part of it fails.</returns>
    internal static string Create(NewAccount account, string password)
    {
        var name = Quote(account.Name);
        if (account.Password.Length == 0)
        {
            return $"CREATE ROLE {name};";
        }

        List<string> lines =
        [
            "SET XACT_ABORT ON;",
            "BEGIN TRANSACTION;",
            $"CREATE LOGIN {name} WITH PASSWORD = {SqlServerLiteral.National(password)};",
            $"CREATE USER {name} FOR LOGIN {name};",
        ];
        if (account.CreatesDatabases)
        {
            lines.Add($"ALTER SERVER ROLE dbcreator ADD MEMBER {name};");
        }

        if (account.CreatesUsers)
        {
            lines.Add($"ALTER SERVER ROLE securityadmin ADD MEMBER {name};");
            lines.Add($"ALTER ROLE db_accessadmin ADD MEMBER {name};");
        }

        lines.Add("COMMIT;");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Writes the statements that give rights.</summary>
    /// <param name="grant">Rights and their target.</param>
    /// <param name="rights">Rights on rows. Those on everything have another name.</param>
    /// <returns>The script.</returns>
    internal static string Grant(NewGrant grant, string rights)
    {
        var target = grant.Target;
        var user = Quote(grant.User);
        var all = grant.Level is GrantLevel.All ? Everything : rights;
        var option = grant.MayPassOn ? " WITH GRANT OPTION" : string.Empty;
        return target.Kind switch
        {
            CatalogKind.Schema when grant.Level is GrantLevel.All => string.Join(
                Environment.NewLine,
                $"GRANT {all} ON SCHEMA::{Quote(target.Name)} TO {user}{option};",
                $"GRANT CREATE TABLE, CREATE VIEW, CREATE PROCEDURE, CREATE FUNCTION TO {user};"),
            CatalogKind.Schema => $"GRANT {all} ON SCHEMA::{Quote(target.Name)} TO {user}{option};",
            CatalogKind.Table => $"GRANT {all} ON OBJECT::{Quote(target.Schema ?? Owner)}.{Quote(target.Name)} TO {user}{option};",
            _ => $"GRANT {all} ON DATABASE::{Quote(target.Name)} TO {user}{option};",
        };
    }

    /// <summary>Writes the statement that takes rights away, or that ends their refusal.</summary>
    /// <param name="row">Row of the list of rights.</param>
    /// <param name="rights">Rights to remove.</param>
    /// <returns>The statement.</returns>
    internal static string Revoke(AdminRow row, string rights)
    {
        var (kind, name) = (row.Text(AdminNames.Kind), Quote(row.Text(AdminNames.Name)));
        var place = row.Text(AdminNames.Schema) is { Length: > 0 } schema ? $"{Quote(schema)}.{name}" : name;
        var securable = Array.IndexOf(Securables, kind) < 0 ? "OBJECT" : kind.ToUpperInvariant();
        if (kind == AdminNames.Column)
        {
            var column = Quote(row.Text(AdminNames.Column));
            rights = string.Join(", ", Array.ConvertAll(rights.Split(", "), right => $"{right} ({column})"));
        }

        var giver = row.Text(AdminNames.GivenBy);
        var cascade = row.Flag(AdminNames.MayPassOn) ? " CASCADE" : string.Empty;
        var author = giver.Length == 0 || giver == Owner ? string.Empty : $" AS {Quote(giver)}";
        return $"REVOKE {rights} ON {securable}::{place} FROM {Quote(row.Text(AdminNames.User))}{cascade}{author};";
    }

    /// <summary>Quotes a name.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Quote(string name) => SqlName.Quote(name, '[', ']');
}
