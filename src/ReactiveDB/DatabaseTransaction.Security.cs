// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages permission changes and authorizes mutation targets.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Tests privilege applicability.</summary>
    /// <param name="kind">Target category.</param>
    /// <param name="privilege">Requested privilege.</param>
    /// <returns>Whether the privilege applies.</returns>
    private static bool SupportsPrivilege(SqlSecurityObjectKind kind, SqlPrivilege privilege) => kind switch
    {
        SqlSecurityObjectKind.Database => privilege == SqlPrivilege.Connect,
        SqlSecurityObjectKind.Schema => privilege == SqlPrivilege.Usage,
        SqlSecurityObjectKind.Table or SqlSecurityObjectKind.View => privilege is SqlPrivilege.Select or SqlPrivilege.Insert or SqlPrivilege.Update or SqlPrivilege.Delete,
        SqlSecurityObjectKind.Function or SqlSecurityObjectKind.Macro => privilege == SqlPrivilege.Execute,
        _ => privilege == SqlPrivilege.Use,
    };

    /// <summary>Validates the privilege and object kind pairing.</summary>
    /// <param name="command">Permission statement.</param>
    /// <exception cref="FormatException">A privilege does not apply to the object category.</exception>
    private static void ValidatePrivileges(SqlSecurityStatement command)
    {
        if (command.ObjectKind is not { } kind)
        {
            return;
        }

        foreach (var privilege in command.Privileges)
        {
            if (!SupportsPrivilege(kind, privilege))
            {
                throw new FormatException("The privilege is invalid for this object category.");
            }
        }
    }

    /// <summary>Detects reads of write-target rows by a mutation.</summary>
    /// <param name="command">Parsed mutation.</param>
    /// <param name="privilege">Primary mutation privilege.</param>
    /// <returns>Whether target rows must be readable.</returns>
    private static bool ReadsMutationTarget(Match command, SqlPrivilege privilege) =>
        (privilege == SqlPrivilege.Update && !WritesOnlyConstants(command.Groups["set"].Value))
        || command.Groups["filter"].Success || command.Groups["using"].Success
        || command.Groups["output"].Success || command.Groups["change"].Success
        || command.Groups["skip"].Success || command.Groups["conflict"].Success;

    /// <summary>Recognizes a SET list made solely of assignments from SQL literals.</summary>
    /// <param name="assignments">Parsed SET clause.</param>
    /// <returns>Whether the update can assign without reading its target columns.</returns>
    private static bool WritesOnlyConstants(string assignments)
    {
        foreach (var assignment in SqlGrammar.Split(assignments))
        {
            var separator = assignment.IndexOf('=');
            if (separator < 0 || !IsConstant(assignment[(separator + 1)..].Trim()))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether a value is one constant token.</summary>
    /// <param name="value">Right hand side of an assignment.</param>
    /// <returns>Whether it is a literal.</returns>
    private static bool IsConstant(string value)
    {
        const int literalAndEnd = 2;
        var tokens = SqlTokens.Tokenize(value);
        return tokens.Count == literalAndEnd && (tokens[0].Kind == SqlTokenKind.Text
            || SqlTokens.Upper(value, tokens[0]) is "NULL" or "TRUE" or "FALSE"
            || long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _));
    }

    /// <summary>Checks functions in defaults and generated columns before a write evaluates them.</summary>
    /// <param name="target">Destination relation.</param>
    /// <param name="privilege">Operation on the destination.</param>
    /// <param name="permissions">Captured authorization.</param>
    private static void AuthorizeStoredExpressions(ITableState target, SqlPrivilege privilege, SqlPermissionContext permissions)
    {
        if (target is not SqlTable table || privilege == SqlPrivilege.Delete)
        {
            return;
        }

        foreach (var column in table.Layout.Columns)
        {
            if ((column.GeneratedExpression ?? column.DefaultLiteral) is { } expression)
            {
                SqlSecuritySql.CheckFunctions(expression, permissions);
            }
        }
    }

    /// <summary>Applies a catalog or owner session statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="permissions">Authorization for a restricted session.</param>
    /// <returns>Whether the statement was applied.</returns>
    private bool TryDefineSecurityStatement(string sql, SqlPermissionContext? permissions) =>
        ApplySecurity(sql) || (permissions is null && Define(sql));

    /// <summary>Stages a permission command.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether the statement was a permission command.</returns>
    private bool ApplySecurity(string sql)
    {
        if (!SqlSecuritySql.MayAdminister(sql.AsSpan().TrimStart()) || SqlSecurityStatement.TryParse(sql) is not { } command)
        {
            return false;
        }

        var principal = SqlPermissionContext.Current?.Principal ?? SqlSecurityCatalog.Owner;
        var name = command.ObjectKind is { } kind ? SecurityTarget(kind, command.ObjectName!) : null;
        ValidatePrivileges(command);

        _definitions = _definitions with { Security = _definitions.Security.Apply(command, principal, name) };
        return true;
    }

    /// <summary>Checks an eligible statement and expands its source names.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="permissions">Captured authorization, when restricted.</param>
    /// <returns>Bound mutation text.</returns>
    private string BindSecurityMutation(string sql, SqlPermissionContext? permissions)
    {
        if (permissions is null)
        {
            return SqlNameBinder.Bind(sql, NameScope());
        }

        if (SqlSecuritySql.Head(sql) is not ("INSERT" or "UPDATE" or "DELETE" or "WITH" or "COPY"))
        {
            throw SqlSecurityCatalog.Denied();
        }

        var bound = SqlNameBinder.Bind(sql, NameScope());
        SqlSecuritySql.CheckFunctions(bound, permissions);
        return bound;
    }

    /// <summary>Resolves the permission target in the staged catalog.</summary>
    /// <param name="kind">Target category.</param>
    /// <param name="name">Requested name.</param>
    /// <returns>Resolved name.</returns>
    private string SecurityTarget(SqlSecurityObjectKind kind, string name)
    {
        // Relations and macros are stored under their encoded names, and grants must carry the same key. A schema grant keeps the written name.
        if (!SecurityTargetExists(kind, name))
        {
            var stored = SqlQuotedNames.EncodeKey(name);
            var encoded = kind is SqlSecurityObjectKind.Schema or SqlSecurityObjectKind.Table or SqlSecurityObjectKind.View or SqlSecurityObjectKind.Macro
                && SecurityTargetExists(kind, stored);
            if (!encoded)
            {
                throw SqlSecurityCatalog.Denied();
            }

            name = kind == SqlSecurityObjectKind.Schema ? name : stored;
        }

        return SqlSchemaNames.IsTemporary(name) ? throw SqlSecurityCatalog.Denied() : name;
    }

    /// <summary>Looks up a grant target in its own catalog namespace.</summary>
    /// <param name="kind">Target category.</param>
    /// <param name="name">Requested name.</param>
    /// <returns>Whether the target exists.</returns>
    private bool SecurityTargetExists(SqlSecurityObjectKind kind, string name)
    {
        if (kind == SqlSecurityObjectKind.Database)
        {
            return name.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase);
        }

        if (kind == SqlSecurityObjectKind.Schema)
        {
            return _definitions.HasSchema(name);
        }

        if (kind == SqlSecurityObjectKind.Function)
        {
            return SqlPermissionContext.IsNativeFunction(name);
        }

        if (kind == SqlSecurityObjectKind.Destination)
        {
            return !string.IsNullOrWhiteSpace(name);
        }

        if (kind == SqlSecurityObjectKind.Macro)
        {
            return _definitions.Macros.ContainsKey(name);
        }

        var target = Find(name);
        return kind == SqlSecurityObjectKind.View ? target is SqlView : target is not (null or SqlView);
    }

    /// <summary>Moves view grants and owner authorization with the view.</summary>
    /// <param name="source">Previous catalog name.</param>
    /// <param name="destination">New catalog name.</param>
    private void RenameSecurityView(string source, string destination)
    {
        var current = _definitions.Security;
        var renamed = current.Rename(SqlSecurityObjectKind.View, source, destination);
        if (current.IsOwnerView(source))
        {
            renamed = renamed.WithOwnerView(destination, SearchPath);
        }

        if (!ReferenceEquals(current, renamed))
        {
            _definitions = _definitions with { Security = renamed };
        }
    }

    /// <summary>Removes grants when a relation leaves the catalog.</summary>
    /// <param name="name">Resolved relation key.</param>
    private void RemoveSecurityRelation(string name)
    {
        if (!_definitions.Security.IsEmpty)
        {
            _definitions = _definitions with
            {
                Security = _definitions.Security.Remove(SqlSecurityObjectKind.Table, name).Remove(SqlSecurityObjectKind.View, name).WithoutOwnerView(name),
            };
        }
    }

    /// <summary>Removes grants to a dropped schema and its macros.</summary>
    /// <param name="schema">Resolved schema name.</param>
    /// <param name="macros">Macros removed with the schema.</param>
    private void RemoveSchemaSecurity(string schema, IEnumerable<string> macros)
    {
        RemoveSecurityObject(SqlSecurityObjectKind.Schema, SqlQuotedNames.Decode(schema));
        foreach (var macro in macros)
        {
            RemoveSecurityObject(SqlSecurityObjectKind.Macro, macro);
        }
    }

    /// <summary>Removes grants to a dropped catalog object.</summary>
    /// <param name="kind">Target category.</param>
    /// <param name="name">Resolved target name.</param>
    private void RemoveSecurityObject(SqlSecurityObjectKind kind, string name)
    {
        var before = _definitions.Security;
        var after = before.Remove(kind, name);
        if (!ReferenceEquals(before, after))
        {
            _definitions = _definitions with { Security = after };
        }
    }

    /// <summary>Checks the privileges implied by a parsed mutation.</summary>
    /// <param name="command">Parsed mutation.</param>
    /// <param name="name">Resolved destination.</param>
    private void AuthorizeMutation(Match command, string name)
    {
        if (SqlPermissionContext.Current is not { } permissions)
        {
            return;
        }

        var verb = SqlSecuritySql.Head(command.Value);
        var privilege = verb switch
        {
            "INSERT" => SqlPrivilege.Insert,
            "UPDATE" => SqlPrivilege.Update,
            "DELETE" => SqlPrivilege.Delete,
            _ => throw SqlSecurityCatalog.Denied(),
        };
        var table = Resolve(name);
        permissions.Relation(name, table, privilege);
        AuthorizeStoredExpressions(table, privilege, permissions);
        if (Related(name))
        {
            throw SqlSecurityCatalog.Denied();
        }

        if (ReadsMutationTarget(command, privilege))
        {
            permissions.Relation(name, table, SqlPrivilege.Select);
        }

        if (command.Groups["change"].Success)
        {
            permissions.Relation(name, table, SqlPrivilege.Update);
        }

        if (command.Groups["conflict"].Value.Equals("REPLACE", StringComparison.OrdinalIgnoreCase))
        {
            permissions.Relation(name, table, SqlPrivilege.Delete);
        }
    }
}
