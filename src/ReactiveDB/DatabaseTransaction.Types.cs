// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages named logical type catalog changes.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Normalizes identifier parts.</summary>
    /// <param name="text">Qualified name.</param>
    /// <returns>Decoded components.</returns>
    /// <exception cref="FormatException">Reserved separator.</exception>
    private static string[] SplitTypeName(string text)
    {
        var parts = text.Split('.');
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = parts[index].Trim().Trim('"');
            if (parts[index].Contains(SqlSchemaNames.Separator))
            {
                throw new FormatException("Type identifiers contain a reserved separator.");
            }
        }

        return parts;
    }

    /// <summary>Creates or removes a named type in its own catalog namespace.</summary>
    /// <param name="match">Parsed statement.</param>
    /// <exception cref="FormatException">An invalid name or declaration.</exception>
    /// <exception cref="KeyNotFoundException">Unknown catalog or schema.</exception>
    /// <exception cref="InvalidOperationException">The type already exists.</exception>
    private void ChangeType(Match match)
    {
        var groups = match.Groups;
        var drop = groups["drop"].Success;
        var name = TypeName(groups["name"].Value, drop);
        if (drop)
        {
            DropType(name, groups[Optional].Success, groups["cascade"].Success);
            return;
        }

        if (_definitions.Types.ContainsKey(name))
        {
            _ = groups[Preserve].Success ? name : throw new InvalidOperationException($"Type '{SqlSchemaNames.Display(name)}' already exists.");
            return;
        }

        var type = SqlNamedType.Create(name, Guid.NewGuid(), groups["body"].Value.Trim(), _definitions);
        _definitions = _definitions with { Types = _definitions.Types.Add(name, type) };
    }

    /// <summary>Resolves an explicit qualified type name or searches the session path.</summary>
    /// <param name="text">Name as written.</param>
    /// <param name="lookup">Whether an existing type is sought.</param>
    /// <returns>Encoded catalog key.</returns>
    /// <exception cref="FormatException">A reserved separator or temporary schema.</exception>
    /// <exception cref="KeyNotFoundException">An unknown schema or catalog.</exception>
    private string TypeName(string text, bool lookup)
    {
        var parts = SplitTypeName(text);
        var start = 0;
        if (parts.Length == 3)
        {
            if (!parts[0].Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
            {
                throw new KeyNotFoundException($"Unknown catalog '{parts[0]}'.");
            }

            start = 1;
        }

        var leaf = parts[^1];
        if (parts.Length - start == 1 && lookup)
        {
            foreach (var item in Basis.SearchPath)
            {
                var key = SqlSchemaNames.Key(item, leaf);
                if (_definitions.Types.ContainsKey(key))
                {
                    return key;
                }
            }
        }

        var schema = NameScope().Schema(parts.Length - start == 1 ? Basis.SearchPath[0] : parts[start]);
        if (schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("Named types cannot belong to the temp schema.");
        }

        return SqlSchemaNames.Key(schema, leaf);
    }
}
