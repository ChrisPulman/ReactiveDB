// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Writes the statements for accounts and rights of every server.</summary>
internal static class AccessSql
{
    /// <summary>Text shown instead of a password.</summary>
    internal const string Hidden = "••••••";

    /// <summary>Rights of accounts that only read rows.</summary>
    private const string Read = "SELECT";

    /// <summary>Rights of accounts that also change rows.</summary>
    private const string Change = "SELECT, INSERT, UPDATE, DELETE";

    /// <summary>Every right.</summary>
    private const string Everything = "ALL PRIVILEGES";

    /// <summary>Accounts of everyone on PostgreSQL, whose name is a keyword.</summary>
    private const string Everyone = "PUBLIC";

    /// <summary>Text between the name and the computer in the list of MySQL and MariaDB.</summary>
    private const string At = "'@'";

    /// <summary>Name that stands for every database of a server.</summary>
    private const string AnyName = "*";

    /// <summary>Reports whether the statements suit a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether accounts can be created and rights can be changed.</returns>
    internal static bool Supports(ProviderSession session) => !session.IsReadOnly && session.Provider != ProviderDialect.Sqlite;

    /// <summary>Writes the statement that creates an account.</summary>
    /// <param name="session">Source.</param>
    /// <param name="account">New account.</param>
    /// <param name="isHidden">Whether the password is left out, for text on the screen.</param>
    /// <returns>The statement.</returns>
    internal static string Create(ProviderSession session, NewAccount account, bool isHidden)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            return SqlServerAccess.Create(account, isHidden ? Hidden : account.Password);
        }

        var password = session.Dialect.Literal(isHidden ? Hidden : account.Password);
        if (session.Provider == ProviderDialect.MySql)
        {
            return $"CREATE USER {session.Dialect.Literal(account.Name)}@{session.Dialect.Literal(account.Host)} IDENTIFIED BY {password};";
        }

        var sql = $"CREATE ROLE {session.Provider.Quote(account.Name)} WITH {(account.Password.Length == 0 ? "NOLOGIN" : $"LOGIN PASSWORD {password}")}";
        return $"{sql}{(account.CreatesDatabases ? " CREATEDB" : string.Empty)}{(account.CreatesUsers ? " CREATEROLE" : string.Empty)};";
    }

    /// <summary>Writes the statements that give rights.</summary>
    /// <param name="session">Source.</param>
    /// <param name="grant">Rights and their target.</param>
    /// <returns>The script.</returns>
    internal static string Grant(ProviderSession session, NewGrant grant)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            return SqlServerAccess.Grant(grant, RightsOf(grant.Level));
        }

        var account = $"{Account(session, grant.User)}{(grant.MayPassOn ? " WITH GRANT OPTION" : string.Empty)}";
        if (session.Provider == ProviderDialect.MySql)
        {
            return $"GRANT {RightsOf(grant.Level)} ON {MySqlTarget(session, grant)} TO {account};";
        }

        return grant.Target switch
        {
            { Kind: CatalogKind.Schema, Name: var schema } => GrantSchema(session.Provider.Quote(schema), Account(session, grant.User), account, grant),
            { Kind: CatalogKind.Table } table => string.Join(
                Environment.NewLine,
                $"GRANT USAGE ON SCHEMA {session.Provider.Quote(table.Schema ?? "public")} TO {Account(session, grant.User)};",
                $"GRANT {RightsOf(grant.Level)} ON TABLE {session.Dialect.Relation(table)} TO {account};"),

            // A PostgreSQL database has rights to connect to it. Those on rows belong to its schemas.
            _ => $"GRANT {(grant.Level is GrantLevel.All ? Everything : "CONNECT, TEMPORARY")} ON DATABASE {session.Provider.Quote(grant.Target.Name)} TO {account};",
        };
    }

    /// <summary>Writes the statement that takes rights away.</summary>
    /// <param name="session">Source.</param>
    /// <param name="row">Row of the list of rights.</param>
    /// <param name="rights">Rights to remove.</param>
    /// <returns>The statement.</returns>
    internal static string Revoke(ProviderSession session, AdminRow row, string rights)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            return SqlServerAccess.Revoke(row, rights);
        }

        var (kind, name) = (row.Text(AdminNames.Kind), row.Text(AdminNames.Name));
        var account = Account(session, row.Text(AdminNames.User));
        if (session.Provider == ProviderDialect.MySql)
        {
            // The server lists a database exactly as it was granted, including escaped wildcards.
            var target = kind switch
            {
                "Server" => "*.*",
                "Database" => $"{session.Provider.Quote(name)}.*",
                _ => session.Dialect.Relation(new(CatalogKind.Table, name, row.Text(AdminNames.Schema))),
            };
            return $"REVOKE {rights} ON {target} FROM {account};";
        }

        if (kind is AdminNames.NewTables or AdminNames.NewSequences)
        {
            var (owner, objects) = (session.Provider.Quote(row.Text(AdminNames.Owner)), kind == AdminNames.NewTables ? "TABLES" : "SEQUENCES");
            return $"ALTER DEFAULT PRIVILEGES FOR ROLE {owner} IN SCHEMA {session.Provider.Quote(name)} REVOKE {rights} ON {objects} FROM {account};";
        }

        var quoted = row.Text(AdminNames.Schema) is { Length: > 0 } schema ? session.Dialect.Relation(new(CatalogKind.Table, name, schema)) : session.Provider.Quote(name);
        return $"REVOKE {rights} ON {kind.ToUpperInvariant()} {quoted} FROM {account};";
    }

    /// <summary>Writes the rights of a level.</summary>
    /// <param name="level">Extent of the rights.</param>
    /// <returns>SQL keywords.</returns>
    private static string RightsOf(GrantLevel level) => level switch
    {
        GrantLevel.Read => Read,
        GrantLevel.Change => Change,
        _ => Everything,
    };

    /// <summary>Writes the statements for every table of a PostgreSQL schema.</summary>
    /// <param name="schema">Quoted schema.</param>
    /// <param name="user">Account.</param>
    /// <param name="account">Account with its option.</param>
    /// <param name="grant">Rights.</param>
    /// <returns>The script.</returns>
    private static string GrantSchema(string schema, string user, string account, NewGrant grant)
    {
        var rights = RightsOf(grant.Level);
        List<string> lines =
        [
            $"GRANT {(grant.Level is GrantLevel.All ? Everything : "USAGE")} ON SCHEMA {schema} TO {user};",
            $"GRANT {rights} ON ALL TABLES IN SCHEMA {schema} TO {account};",
        ];
        if (grant.Level is not GrantLevel.Read)
        {
            // Inserting into a table with a serial column needs its sequence.
            lines.Add($"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {schema} TO {user};");
        }

        if (!grant.IsLasting)
        {
            return string.Join(Environment.NewLine, lines);
        }

        lines.Add($"ALTER DEFAULT PRIVILEGES IN SCHEMA {schema} GRANT {rights} ON TABLES TO {account};");
        if (grant.Level is not GrantLevel.Read)
        {
            lines.Add($"ALTER DEFAULT PRIVILEGES IN SCHEMA {schema} GRANT USAGE, SELECT ON SEQUENCES TO {user};");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Formats an account.</summary>
    /// <param name="session">Source.</param>
    /// <param name="user">Account as the server lists it. MySQL and MariaDB list it between quotes, with its computer, and do not protect quotes inside its name.</param>
    /// <returns>The SQL name.</returns>
    private static string Account(ProviderSession session, string user)
    {
        if (session.Provider != ProviderDialect.MySql)
        {
            return user == Everyone ? user : session.Provider.Quote(user);
        }

        var at = user.LastIndexOf(At, StringComparison.Ordinal);
        if (at < 1)
        {
            return user;
        }

        var (name, host) = (user[1..at], user[(at + At.Length)..^1]);

        // MariaDB lists a role with an empty computer but does not accept one.
        return host.Length == 0 ? session.Dialect.Literal(name) : $"{session.Dialect.Literal(name)}@{session.Dialect.Literal(host)}";
    }

    /// <summary>Formats the target of rights on MySQL and MariaDB.</summary>
    /// <param name="session">Source.</param>
    /// <param name="grant">Rights and their target.</param>
    /// <returns>The SQL name.</returns>
    private static string MySqlTarget(ProviderSession session, NewGrant grant) => grant.Target switch
    {
        { Kind: CatalogKind.Table } table => session.Dialect.Relation(table),
        { Name: { Length: > 0 } name } when name != AnyName => $"{session.Provider.Quote(Escape(name))}.*",
        _ => "*.*",
    };

    /// <summary>Protects the characters of a database name that stand for any other character in a grant.</summary>
    /// <param name="name">Database.</param>
    /// <returns>The pattern that matches only this database.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Escape(string name) => name.Replace("_", @"\_", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal);
}
