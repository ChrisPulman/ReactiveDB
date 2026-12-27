// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A completely parsed role or object permission mutation.</summary>
/// <param name="Action">Mutation kind.</param>
/// <param name="Roles">Role names for role mutations.</param>
/// <param name="Grantees">Recipients of membership or privileges.</param>
/// <param name="Privileges">Requested object privileges.</param>
/// <param name="ObjectKind">Object category for privilege mutations.</param>
/// <param name="ObjectName">Decoded catalog name, with schema qualification encoded.</param>
/// <param name="GrantOption">Whether delegation is granted.</param>
/// <param name="GrantOptionOnly">Whether only delegation is revoked.</param>
/// <param name="Cascade">Whether dependent grants must be removed.</param>
internal sealed record SqlSecurityStatement(
    SqlSecurityAction Action,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Grantees,
    IReadOnlyList<SqlPrivilege> Privileges,
    SqlSecurityObjectKind? ObjectKind,
    string? ObjectName,
    bool GrantOption,
    bool GrantOptionOnly,
    bool Cascade)
{
    /// <summary>Parses permission SQL, rejecting incomplete or unsupported security clauses.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>The mutation, or null for unrelated SQL.</returns>
    /// <exception cref="FormatException">Malformed security SQL.</exception>
    internal static SqlSecurityStatement? TryParse(string sql)
    {
        var normalized = SqlComments.Normalize(sql);
        return new Parser(normalized).Parse();
    }

    /// <summary>Consumes security statement tokens in grammar order.</summary>
    /// <param name="sql">Normalized statement text.</param>
    private sealed class Parser(string sql)
    {
        /// <summary>The privilege delegation keyword.</summary>
        private const string GrantKeyword = "GRANT";

        /// <summary>Privilege keywords accepted by GRANT and REVOKE.</summary>
        private static readonly Dictionary<string, SqlPrivilege> PrivilegeNames = new(StringComparer.Ordinal)
        {
            ["CONNECT"] = SqlPrivilege.Connect,
            ["USAGE"] = SqlPrivilege.Usage,
            ["SELECT"] = SqlPrivilege.Select,
            ["INSERT"] = SqlPrivilege.Insert,
            ["UPDATE"] = SqlPrivilege.Update,
            ["DELETE"] = SqlPrivilege.Delete,
            ["EXECUTE"] = SqlPrivilege.Execute,
            ["USE"] = SqlPrivilege.Use,
        };

        /// <summary>Object keywords accepted after ON.</summary>
        private static readonly Dictionary<string, SqlSecurityObjectKind> ObjectNames = new(StringComparer.Ordinal)
        {
            ["DATABASE"] = SqlSecurityObjectKind.Database,
            ["SCHEMA"] = SqlSecurityObjectKind.Schema,
            ["TABLE"] = SqlSecurityObjectKind.Table,
            ["VIEW"] = SqlSecurityObjectKind.View,
            ["FUNCTION"] = SqlSecurityObjectKind.Function,
            ["MACRO"] = SqlSecurityObjectKind.Macro,
            ["DESTINATION"] = SqlSecurityObjectKind.Destination,
        };

        /// <summary>The token sequence including its end marker.</summary>
        private readonly List<SqlToken> _tokens = SqlTokens.Tokenize(sql);

        /// <summary>The next token to consume.</summary>
        private int _position;

        /// <summary>Parses the complete statement.</summary>
        /// <returns>The mutation or null for unrelated SQL.</returns>
        internal SqlSecurityStatement? Parse()
        {
            var first = Word();
            if (first is "CREATE" or "DROP")
            {
                return Take("ROLE") ? ParseRole(first) : null;
            }

            return first is GrantKeyword or "REVOKE" ? ParseGrant(first == GrantKeyword) : null;
        }

        /// <summary>Checks the lexical form of a catalog identifier.</summary>
        /// <param name="kind">Token category.</param>
        /// <param name="text">Token text.</param>
        /// <returns>Whether the token can be decoded as an identifier.</returns>
        private static bool IsIdentifier(SqlTokenKind kind, string text) => kind switch
        {
            SqlTokenKind.Quoted => text.Length >= 2 && text[^1] == '"',
            SqlTokenKind.Word => char.IsLetter(text[0]) || text[0] == '_',
            _ => false,
        };

        /// <summary>Creates the malformed statement error.</summary>
        /// <returns>The parse error.</returns>
        private static FormatException Invalid() => new("Invalid or unsupported security statement.");

        /// <summary>Resolves a privilege keyword.</summary>
        /// <param name="name">Privilege text.</param>
        /// <returns>The requested privilege.</returns>
        private static SqlPrivilege ParsePrivilege(string name) =>
            PrivilegeNames.TryGetValue(name.ToUpperInvariant(), out var privilege) ? privilege : throw Invalid();

        /// <summary>Resolves the permission mutation category.</summary>
        /// <param name="grant">Whether privileges are granted.</param>
        /// <param name="kind">The target category.</param>
        /// <returns>The mutation category.</returns>
        private static SqlSecurityAction ResolveAction(bool grant, SqlSecurityObjectKind? kind)
        {
            if (kind is null)
            {
                return grant ? SqlSecurityAction.GrantMembership : SqlSecurityAction.RevokeMembership;
            }

            return grant ? SqlSecurityAction.GrantPrivilege : SqlSecurityAction.RevokePrivilege;
        }

        /// <summary>Parses creation or removal of a role.</summary>
        /// <param name="first">The opening keyword.</param>
        /// <returns>The parsed mutation.</returns>
        private SqlSecurityStatement ParseRole(string first)
        {
            var role = Name();
            var cascade = first == "DROP" && Take("CASCADE");
            if (!cascade && first == "DROP")
            {
                _ = Take("RESTRICT");
            }

            End();
            return new(first == "CREATE" ? SqlSecurityAction.CreateRole : SqlSecurityAction.DropRole, [role], [], [], null, null, false, false, cascade);
        }

        /// <summary>Parses membership or object permission changes.</summary>
        /// <param name="grant">Whether permissions are granted.</param>
        /// <returns>The parsed mutation.</returns>
        private SqlSecurityStatement ParseGrant(bool grant)
        {
            var optionOnly = ParseOptionOnly(grant);

            var names = Names();
            SqlSecurityObjectKind? kind = null;
            string? objectName = null;
            List<SqlPrivilege> privileges = [];
            if (Take("ON"))
            {
                (kind, objectName) = ParseObject(names, privileges);
            }
            else if (optionOnly)
            {
                throw Invalid();
            }

            Require(grant ? "TO" : "FROM");
            var grantees = Names();
            var option = ParseGrantOption(grant, kind);

            var cascading = ParseCascade(grant);
            End();
            var action = ResolveAction(grant, kind);
            return new(action, kind is null ? names : [], grantees, privileges, kind, objectName, option, optionOnly, cascading);
        }

        /// <summary>Consumes delegation revocation modifiers.</summary>
        /// <param name="grant">Whether privileges are granted.</param>
        /// <returns>Whether only delegation is revoked.</returns>
        private bool ParseOptionOnly(bool grant)
        {
            var optionOnly = !grant && Take(GrantKeyword);
            if (optionOnly)
            {
                Require("OPTION");
                Require("FOR");
            }

            return optionOnly;
        }

        /// <summary>Consumes dependent grant handling.</summary>
        /// <param name="grant">Whether privileges are granted.</param>
        /// <returns>Whether dependent grants are revoked.</returns>
        private bool ParseCascade(bool grant)
        {
            var cascading = !grant && Take("CASCADE");
            if (!grant && !cascading)
            {
                _ = Take("RESTRICT");
            }

            return cascading;
        }

        /// <summary>Consumes optional privilege delegation.</summary>
        /// <param name="grant">Whether privileges are granted.</param>
        /// <param name="kind">The object category when present.</param>
        /// <returns>Whether delegation is granted.</returns>
        private bool ParseGrantOption(bool grant, SqlSecurityObjectKind? kind)
        {
            if (!grant || !Take("WITH"))
            {
                return false;
            }

            if (kind is null)
            {
                throw Invalid();
            }

            Require(GrantKeyword);
            Require("OPTION");
            return true;
        }

        /// <summary>Parses privileges and their object target.</summary>
        /// <param name="names">Privilege names.</param>
        /// <param name="privileges">Destination privilege list.</param>
        /// <returns>The object category and name.</returns>
        private (SqlSecurityObjectKind Kind, string Name) ParseObject(List<string> names, List<SqlPrivilege> privileges)
        {
            foreach (var name in names)
            {
                privileges.Add(ParsePrivilege(name));
            }

            var kind = ParseObjectKind();
            var objectName = Name();
            if (_tokens[_position].Kind == SqlTokenKind.Dot)
            {
                _position++;
                objectName = SqlSchemaNames.Key(objectName, Name());
            }

            return (kind, objectName);
        }

        /// <summary>Consumes the object category keyword.</summary>
        /// <returns>The target category.</returns>
        private SqlSecurityObjectKind ParseObjectKind() =>
            ObjectNames.TryGetValue(Word(), out var kind) ? kind : throw Invalid();

        /// <summary>Consumes an unquoted keyword.</summary>
        /// <returns>The uppercase keyword.</returns>
        private string Word()
        {
            var token = _tokens[_position];
            if (token.Kind != SqlTokenKind.Word)
            {
                return string.Empty;
            }

            _position++;
            return SqlTokens.Upper(sql, token);
        }

        /// <summary>Consumes a matching keyword.</summary>
        /// <param name="keyword">Expected keyword.</param>
        /// <returns>Whether the keyword matched.</returns>
        private bool Take(string keyword)
        {
            var token = _tokens[_position];
            if (token.Kind != SqlTokenKind.Word || !SqlTokens.Text(sql, token).Equals(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _position++;
            return true;
        }

        /// <summary>Requires a matching keyword.</summary>
        /// <param name="keyword">Expected keyword.</param>
        private void Require(string keyword)
        {
            if (!Take(keyword))
            {
                throw Invalid();
            }
        }

        /// <summary>Consumes a catalog identifier.</summary>
        /// <returns>The decoded name.</returns>
        private string Name()
        {
            var token = _tokens[_position];
            var text = SqlTokens.Text(sql, token);
            if (!IsIdentifier(token.Kind, text))
            {
                throw Invalid();
            }

            _position++;
            var name = SqlIdentifier.Decode(text);
            return name.Length == 0 ? throw Invalid() : name;
        }

        /// <summary>Consumes comma separated identifiers.</summary>
        /// <returns>The decoded names.</returns>
        private List<string> Names()
        {
            List<string> result = [Name()];
            while (_tokens[_position].Kind == SqlTokenKind.Comma)
            {
                _position++;
                result.Add(Name());
            }

            return result;
        }

        /// <summary>Requires the end of the statement.</summary>
        private void End()
        {
            if (SqlTokens.Text(sql, _tokens[_position]) == ";")
            {
                _position++;
            }

            if (_tokens[_position].Length != 0)
            {
                throw Invalid();
            }
        }
    }
}
