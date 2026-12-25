// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Writes the command lines of the backup tools that belong to a server.</summary>
internal static class BackupCommands
{
    /// <summary>Stands for the empty database that receives a backup.</summary>
    internal const string NewDatabase = "NEW_DATABASE";

    /// <summary>Characters besides letters and digits that need no quotes on a command line.</summary>
    private const string PlainCharacters = "_-./:=@+,";

    /// <summary>Writes the command that backs up a database.</summary>
    /// <param name="session">Server.</param>
    /// <param name="user">Account to sign in with.</param>
    /// <param name="request">What to back up.</param>
    /// <returns>A command line, or a statement for SQL Server.</returns>
    internal static string Write(ProviderSession session, string user, BackupRequest request)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            var path = session.Dialect.Literal(request.File);
            return $"BACKUP DATABASE {session.Provider.Quote(request.Database)} TO DISK = {path} WITH COPY_ONLY, CHECKSUM, COMPRESSION, STATS = 10;";
        }

        var (host, port) = Address(session.Location);
        return session.Provider == ProviderDialect.PostgreSql
            ? Join(
                [
                    "pg_dump",
                    $"--host={host}",
                    $"--port={port}",
                    $"--username={user}",
                    .. request.HasRows ? Array.Empty<string>() : ["--schema-only"],
                    $"--format={(request.IsText ? "plain" : "custom")}",
                    $"--file={request.File}",
                    request.Database,
                ])
            : Join(
                [
                    session.IsMariaDb ? "mariadb-dump" : "mysqldump",
                    $"--host={host}",
                    $"--port={port}",
                    $"--user={user}",
                    "--password",
                    "--single-transaction",
                    "--routines",
                    "--triggers",
                    "--events",
                    .. request.HasRows ? Array.Empty<string>() : ["--no-data"],
                    $"--result-file={request.File}",
                    request.Database,
                ]);
    }

    /// <summary>Writes the command that restores a backup into an existing empty database.</summary>
    /// <param name="session">Server.</param>
    /// <param name="user">Account to sign in with.</param>
    /// <param name="request">What was backed up.</param>
    /// <returns>A command line, or a statement for SQL Server.</returns>
    internal static string WriteRestore(ProviderSession session, string user, BackupRequest request)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            return $"RESTORE VERIFYONLY FROM DISK = {session.Dialect.Literal(request.File)} WITH CHECKSUM;";
        }

        var (host, port) = Address(session.Location);
        if (session.Provider != ProviderDialect.PostgreSql)
        {
            return $"{Join([session.IsMariaDb ? "mariadb" : "mysql", $"--host={host}", $"--port={port}", $"--user={user}", "--password", NewDatabase])} < {Quote(request.File)}";
        }

        string[] server = [$"--host={host}", $"--port={port}", $"--username={user}", $"--dbname={NewDatabase}"];
        return request.IsText ? Join(["psql", .. server, $"--file={request.File}"]) : Join(["pg_restore", .. server, "--no-owner", request.File]);
    }

    /// <summary>Gets the file extension that the tools use.</summary>
    /// <param name="session">Server.</param>
    /// <param name="isText">Whether the backup is an SQL script.</param>
    /// <returns>The extension.</returns>
    internal static string ExtensionOf(ProviderSession session, bool isText)
    {
        if (session.Provider == ProviderDialect.SqlServer)
        {
            return ".bak";
        }

        return session.Provider == ProviderDialect.PostgreSql && !isText ? ".dump" : ".sql";
    }

    /// <summary>Splits the location of a server.</summary>
    /// <param name="location">Host, port and database.</param>
    /// <returns>Host and port.</returns>
    private static (string Host, string Port) Address(string location)
    {
        var server = ServerLocation.Of(location);
        var colon = server.LastIndexOf(':');
        return colon < 0 ? (server, string.Empty) : (server[..colon], server[(colon + 1)..]);
    }

    /// <summary>Joins the parts of a command line.</summary>
    /// <param name="parts">Program and arguments.</param>
    /// <returns>The command line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Join(string[] parts) => string.Join(' ', Array.ConvertAll(parts, Quote));

    /// <summary>Quotes an argument when it needs it.</summary>
    /// <param name="part">Argument.</param>
    /// <returns>Text that every common shell reads as one argument.</returns>
    private static string Quote(string part)
    {
        foreach (var character in part)
        {
            if (!char.IsLetterOrDigit(character) && !PlainCharacters.Contains(character))
            {
                return OperatingSystem.IsWindows()
                    ? $"\"{part.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
                    : $"'{part.Replace("'", "'\\''", StringComparison.Ordinal)}'";
            }
        }

        return part;
    }
}
