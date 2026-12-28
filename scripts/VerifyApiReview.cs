#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TreatWarningsAsErrors=true

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

const string Heading = "## Exported type inventory";

var lines = await File.ReadAllLinesAsync("docs/api-review.md");

var start = Array.IndexOf(lines, Heading);

if (start < 0)
{
    throw new InvalidDataException($"Missing {Heading}.");
}

var documented = new SortedSet<string>(StringComparer.Ordinal);

for (var index = start + 1; index < lines.Length; index++)
{
    var line = lines[index].Trim();
    if (line is not "" and not "| Assembly | Type | Member families |" and not "| --- | --- | --- |" && !documented.Add(line))
    {
        throw new InvalidDataException($"Duplicate API review row: {line}");
    }
}

foreach (var framework in new[] { "net10.0", "net11.0" })
{
    var actual = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var directory in Directory.EnumerateDirectories("src"))
    {
        var assembly = Path.GetFileName(directory);
        var path = Path.Combine(directory, "bin", "Release", framework, $"{assembly}.dll");
        using var stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        var reader = image.GetMetadataReader();
        foreach (var handle in reader.TypeDefinitions)
        {
            var definition = reader.GetTypeDefinition(handle);
            if (ExportedName(reader, definition) is not { } name)
            {
                continue;
            }

            var members = Members(reader, definition);
            _ = actual.Add($"| {assembly} | ``{name}`` | {string.Join(", ", members)} |");
        }
    }

    if (actual.Count == 0 || !actual.SetEquals(documented))
    {
        var missing = new SortedSet<string>(actual, StringComparer.Ordinal);
        missing.ExceptWith(documented);
        var stale = new SortedSet<string>(documented, StringComparer.Ordinal);
        stale.ExceptWith(actual);
        throw new InvalidDataException($"{framework} missing rows:\n{string.Join('\n', missing)}\nStale rows:\n{string.Join('\n', stale)}");
    }

    await Console.Out.WriteLineAsync($"{framework}: verified {actual.Count} exported types and their member families.");
}

// Follow the complete declaring chain. Extension block marker types have no C# name.
static string? ExportedName(MetadataReader reader, TypeDefinition type)
{
    var name = reader.GetString(type.Name);
    return (type.Attributes & TypeAttributes.VisibilityMask) switch
    {
        TypeAttributes.Public => $"{reader.GetString(type.Namespace)}.{name}",
        TypeAttributes.NestedPublic when name.StartsWith("<G>$", StringComparison.Ordinal) || name.StartsWith("<M>$", StringComparison.Ordinal) => null,
        TypeAttributes.NestedPublic when ExportedName(reader, reader.GetTypeDefinition(type.GetDeclaringType())) is { } parent => $"{parent}+{name}",
        _ => null
    };
}

// Group overloads and accessors, retaining constructors, operators and enum constants.
static SortedSet<string> Members(MetadataReader reader, TypeDefinition type)
{
    var names = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var handle in type.GetMethods())
    {
        var method = reader.GetMethodDefinition(handle);
        if ((method.Attributes & MethodAttributes.MemberAccessMask) is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem))
        {
            continue;
        }

        var name = reader.GetString(method.Name);
        if (name != "<Clone>$")
        {
            _ = names.Add(MemberName(name));
        }
    }

    AddFields(reader, type, names);
    return names;
}

// Ignore the runtime backing field on enum types.
static void AddFields(MetadataReader reader, TypeDefinition type, SortedSet<string> names)
{
    foreach (var handle in type.GetFields())
    {
        var field = reader.GetFieldDefinition(handle);
        if ((field.Attributes & FieldAttributes.FieldAccessMask) is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem && reader.GetString(field.Name) != "value__")
        {
            _ = names.Add(reader.GetString(field.Name));
        }
    }
}

// A property occupies one family even when both accessors are public.
static string MemberName(string name) =>
    name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal) ? name["get_".Length..] : name;
