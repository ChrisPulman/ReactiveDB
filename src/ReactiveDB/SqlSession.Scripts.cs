// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parses session syntax without touching the live registries.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Checks session statement syntax.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <param name="verb">Leading keyword.</param>
    /// <returns>Statement execution channel.</returns>
    /// <exception cref="FormatException">Malformed session statement.</exception>
    internal static SqlScriptKind ParseSession(string sql, string verb)
    {
        if (verb == "EXECUTE")
        {
            return Invocation.IsMatch(sql) ? SqlScriptKind.Execute : throw new FormatException("Invalid EXECUTE.");
        }

        var match = Registration.Match(sql);
        if (match.Groups["declaration"] is { Success: true } declaration)
        {
            var (body, _) = SqlPreparedDeclaration.Read(declaration.Value);
            _ = SqlParameters.Prepare(body);
            _ = SqlScriptParser.Parse(body);
        }

        RequireSession(SettingStatement.Match(sql));
        RequireSession(Statement.Match(sql));
        return match.Success || VariableStatement.IsMatch(sql) || SettingStatement.IsMatch(sql) || RejectStatement.IsMatch(sql)
            || Statement.IsMatch(sql)
            ? SqlScriptKind.Command
            : throw new FormatException("Invalid session statement.");
    }

    /// <summary>Resolves a prepared result channel only after earlier registrations have executed.</summary>
    /// <param name="sql">EXECUTE statement.</param>
    /// <returns>Template execution channel.</returns>
    /// <exception cref="InvalidOperationException">Name is not live.</exception>
    internal SqlScriptKind PreparedKind(string sql)
    {
        var name = Invocation.Match(sql).Groups["name"].Value;
        lock (_sessionGate)
        {
            var prepared = _prepared?.GetValueOrDefault(name) ?? throw new InvalidOperationException("Unknown prepared statement.");
            return SqlScriptParser.Parse(prepared.Sql);
        }
    }
}
