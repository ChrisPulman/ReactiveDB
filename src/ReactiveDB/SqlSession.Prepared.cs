// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Prepared SQL templates retained by a single connection.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Statement grammar options.</summary>
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking;

    /// <summary>SQL identifier accepted as a prepared statement name.</summary>
    private const string NamePattern = @"(?<name>[A-Za-z_]\w*)";

    /// <summary>Registration and removal syntax.</summary>
    private static readonly Regex Registration = new(
        @"\A\s*(?:PREPARE\s+" + NamePattern + @"\s*(?<declaration>.+?)|DEALLOCATE\s+(?:PREPARE\s+)?" + NamePattern + @")\s*;?\s*\z",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>Execution syntax.</summary>
    private static readonly Regex Invocation = new(
        @"\A\s*EXECUTE\s+" + NamePattern + @"\s*(?:\((?<args>.*)\))?\s*;?\s*\z",
        Options,
        TimeSpan.FromSeconds(1));

    /// <summary>Named argument with its scalar expression.</summary>
    private static readonly Regex Argument = new(@"\A\s*" + NamePattern + @"\s*:=\s*(?<value>.+)\z", Options, TimeSpan.FromSeconds(1));

    /// <summary>Templates are published under the session gate and read outside it.</summary>
    private Dictionary<string, Prepared>? _prepared;

    /// <summary>Checks for the execution verb before accessing session state.</summary>
    /// <param name="sql">Incoming SQL.</param>
    /// <returns>Whether to bind a prepared invocation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsExecute(string sql) => sql.AsSpan().TrimStart().StartsWith("EXECUTE", StringComparison.OrdinalIgnoreCase);

    /// <summary>Resolves an immutable template and binds scalar arguments exactly once.</summary>
    /// <param name="sql">Execution statement.</param>
    /// <param name="token">Cancellation before binding.</param>
    /// <returns>Bound statement independent of subsequent deallocation.</returns>
    /// <exception cref="InvalidOperationException">The name is not registered.</exception>
    /// <exception cref="ArgumentException">The positional argument count does not match the template.</exception>
    internal BoundSqlParameters Execute(string sql, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var match = Invocation.Match(SqlComments.Normalize(sql));
        Prepared prepared;
        lock (_sessionGate)
        {
            prepared = _prepared?.GetValueOrDefault(match.Groups["name"].Value)
                ?? throw new InvalidOperationException("Unknown prepared statement or invalid EXECUTE.");
        }

        var text = match.Groups["args"].Value;
        var args = string.IsNullOrWhiteSpace(text) ? [] : SqlGrammar.Split(text);
        if (prepared.Template.Named)
        {
            return BindNamed(prepared.Template, args);
        }

        if (args.Length != prepared.Template.ParameterCount)
        {
            throw new ArgumentException("Binding style or value count does not match the template.", nameof(sql));
        }

        var values = new object?[args.Length];
        for (var index = 0; index < args.Length; index++)
        {
            values[index] = Evaluate(args[index]);
        }

        return prepared.Template.BindPrepared(values, prepared.Types);
    }

    /// <summary>Binds named arguments by exact spelling.</summary>
    /// <param name="template">Named template.</param>
    /// <param name="args">Assignments in invocation order.</param>
    /// <returns>Statement with immutable values.</returns>
    /// <exception cref="FormatException">Missing or duplicate argument name.</exception>
    private BoundSqlParameters BindNamed(SqlParameterTemplate template, string[] args)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var arg in args)
        {
            var match = Argument.Match(arg);
            if (!match.Success || !values.TryAdd(match.Groups["name"].Value, Evaluate(match.Groups["value"].Value)))
            {
                throw new FormatException("Expected unique name := value arguments.");
            }
        }

        return template.BindNamed(values);
    }

    /// <summary>Applies one registration or removal without changing persisted catalog state.</summary>
    /// <param name="sql">Incoming SQL.</param>
    /// <returns>Whether the command was handled.</returns>
    /// <exception cref="InvalidOperationException">Duplicate or missing statement name.</exception>
    /// <exception cref="FormatException">Invalid declaration.</exception>
    private bool ApplyPrepared(string sql)
    {
        var match = Registration.Match(SqlComments.Normalize(sql));
        if (!match.Success)
        {
            throw new FormatException("Invalid PREPARE or DEALLOCATE statement.");
        }

        var name = match.Groups["name"].Value;
        var declaration = match.Groups["declaration"];
        if (!declaration.Success)
        {
            lock (_sessionGate)
            {
                return _prepared?.Remove(name) == true ? true : throw new InvalidOperationException("Prepared statement does not exist.");
            }
        }

        using var scope = new SqlStatementLimits.Scope(Limits);
        var (body, types) = SqlPreparedDeclaration.Read(declaration.Value);
        var template = SqlParameters.Prepare(body);
        SqlPreparedType[] conversions = [];
        if (types is not null)
        {
            conversions = Array.ConvertAll(SqlGrammar.Split(types), SqlPreparedType.Bind);
            if (template.Named || conversions.Length != template.ParameterCount)
            {
                throw new FormatException("Declared types must match the positional parameters.");
            }
        }

        lock (_sessionGate)
        {
            _prepared ??= CreateRegistry<Prepared>();
            return _prepared.TryAdd(name, new(template, conversions, body, types)) ? true : throw new InvalidOperationException("Prepared statement already exists.");
        }
    }

    /// <summary>Validated template with optional positional conversions.</summary>
    /// <param name="Template">Reusable parameter lexer output.</param>
    /// <param name="Types">Positional type conversions.</param>
    /// <param name="Sql">Original statement body.</param>
    /// <param name="ParameterTypes">Declared parameter types, when supplied.</param>
    private sealed record Prepared(SqlParameterTemplate Template, SqlPreparedType[] Types, string Sql, string? ParameterTypes);
}
