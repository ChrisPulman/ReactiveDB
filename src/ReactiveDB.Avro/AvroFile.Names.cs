// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Resolves a named definition and its namespace.</summary>
    /// <param name="schema">Named schema definition.</param>
    /// <param name="enclosing">Namespace inherited from its enclosing definition.</param>
    /// <returns>The full name and effective namespace.</returns>
    /// <exception cref="InvalidDataException">The definition name or namespace is malformed.</exception>
    private static (string FullName, string Namespace) DefinitionName(JsonElement schema, string enclosing)
    {
        if (!schema.TryGetProperty("name", out var nameElement)
            || nameElement.ValueKind != JsonValueKind.String)
        {
            throw new InvalidDataException("Avro named definitions require a string name.");
        }

        var name = nameElement.GetString()!;
        string fullName;
        if (name.Contains('.'))
        {
            fullName = ReferenceName(name, string.Empty);
        }
        else
        {
            var effectiveNamespace = enclosing;
            if (schema.TryGetProperty("namespace", out var namespaceElement))
            {
                if (namespaceElement.ValueKind != JsonValueKind.String)
                {
                    throw new InvalidDataException("Avro namespaces must be strings.");
                }

                effectiveNamespace = namespaceElement.GetString()!;
            }

            fullName = ReferenceName(name, effectiveNamespace);
        }

        if (Decoders.ContainsKey(fullName))
        {
            throw new InvalidDataException("Avro named definitions cannot redefine primitive types.");
        }

        var separator = fullName.LastIndexOf('.');
        return (fullName, separator < 0 ? string.Empty : fullName[..separator]);
    }

    /// <summary>Resolves a name relative to an enclosing namespace.</summary>
    /// <param name="name">Simple name or full name.</param>
    /// <param name="enclosing">Enclosing namespace, which may be empty.</param>
    /// <returns>The validated full name.</returns>
    /// <exception cref="InvalidDataException">A name or namespace segment is malformed.</exception>
    private static string ReferenceName(string name, string enclosing)
    {
        foreach (var segment in name.AsSpan().Split('.'))
        {
            ValidateSymbol(name.AsSpan()[segment]);
        }

        if (name.Contains('.') || enclosing.Length == 0)
        {
            return name;
        }

        foreach (var segment in enclosing.AsSpan().Split('.'))
        {
            ValidateSymbol(enclosing.AsSpan()[segment]);
        }

        return $"{enclosing}.{name}";
    }
}
