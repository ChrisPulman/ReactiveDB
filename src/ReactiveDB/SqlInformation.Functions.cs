// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captured function and macro catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Function fields in public ordinal order.</summary>
    private static readonly SqlMetadata FunctionsMetadata = new(
        "database_name database_oid schema_name function_name alias_of function_type description comment tags return_type parameters parameter_types "
        + "varargs macro_definition has_side_effects internal function_oid examples stability categories temporary");

    /// <summary>Enumerates built-ins and every captured macro overload.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Function metadata records.</returns>
    private IEnumerable<object?[]> FunctionsRows(CancellationToken token)
    {
        foreach (var row in SqlBuiltInFunctions.Rows(token))
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }

        foreach (var row in MacroFunctionRows(false, token))
        {
            yield return row;
        }

        foreach (var row in MacroFunctionRows(true, token))
        {
            yield return row;
        }
    }

    /// <summary>Enumerates signatures in one macro namespace.</summary>
    /// <param name="temporary">Whether to enumerate temporary macros.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Macro metadata records.</returns>
    private IEnumerable<object?[]> MacroFunctionRows(bool temporary, CancellationToken token)
    {
        var identity = 0;
        if (temporary)
        {
            foreach (var persisted in definitions.Macros.Values)
            {
                identity += persisted.Signatures.Length;
            }
        }

        var macros = temporary ? definitions.TemporaryMacros : definitions.Macros;
        string[] names = [.. macros.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        foreach (var name in names)
        {
            var macro = macros[name];
            var schema = temporary ? SqlSchemaNames.Temporary : SqlSchemaNames.Split(name).Schema;
            foreach (var signature in macro.Signatures)
            {
                token.ThrowIfCancellationRequested();
                yield return [Catalog, 0, schema, macro.Name, null, signature.Table ? "table_macro" : "macro",
                    null, null, null, null, Array.AsReadOnly(signature.Parameters),
                    signature.Types is null ? null : Array.AsReadOnly(signature.Types), null, signature.Body, null, false, identity, null, null, null, temporary];
                identity++;
            }
        }
    }
}
