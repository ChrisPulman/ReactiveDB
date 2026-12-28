// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Trusted package identities in publication order, with prerequisites first.</summary>
internal static class ReleasePackages
{
    /// <summary>Core library identity.</summary>
    private const string Core = "ReactiveDB";

    /// <summary>Shared relational API identity.</summary>
    private const string Relational = "ReactiveDB.Relational";

    /// <summary>Avro reader identity.</summary>
    private const string Avro = "ReactiveDB.Avro";

    /// <summary>Gets the source project and package IDs.</summary>
    internal static string[] Ids { get; } =
    [
        Core, Relational, Avro, "ReactiveDB.Http", "ReactiveDB.Excel", "ReactiveDB.Orc",
        "ReactiveDB.DeltaLake", "ReactiveDB.Iceberg", "ReactiveDB.MySql",
        "ReactiveDB.PostgreSql", "ReactiveDB.Sqlite", "ReactiveDB.SqlServer",
        "ReactiveDB.Paged", "ReactiveDB.Browser", "ReactiveDB.Sync",
    ];

    /// <summary>Returns the required direct project dependencies for a package.</summary>
    /// <param name="id">Release package ID.</param>
    /// <returns>Direct library references.</returns>
    /// <exception cref="InvalidDataException">The ID is unknown.</exception>
    internal static string[] Dependencies(string? id) => id switch
    {
        Core => [],
        "ReactiveDB.Sqlite" => [Core, Relational],
        "ReactiveDB.PostgreSql" or "ReactiveDB.MySql" or "ReactiveDB.SqlServer" => [Relational],
        "ReactiveDB.Iceberg" => [Core, Avro, "ReactiveDB.Orc"],
        _ => CoreDependencies(id),
    };

    /// <summary>Checks the selected Git tree independently of solution membership.</summary>
    /// <param name="tree">NUL-delimited paths under src from git ls-tree.</param>
    internal static void ValidateSourceTree(string tree)
    {
        var projects = new List<string>();
        foreach (var path in tree.AsSpan().Split('\0'))
        {
            if (tree.AsSpan(path).EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                projects.Add(tree[path]);
            }
        }

        ValidateProjects(projects);
    }

    /// <summary>Checks that the release solution includes every library exactly once.</summary>
    /// <param name="projects">Solution-relative paths of source projects.</param>
    /// <exception cref="InvalidDataException">A catalog entry is missing, duplicated or unrecognized.</exception>
    internal static void ValidateProjects(IEnumerable<string> projects)
    {
        var expected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in Ids)
        {
            _ = expected.Add($"src/{id}/{id}.csproj");
        }

        foreach (var project in projects)
        {
            if (!expected.Remove(project.Replace('\\', '/')))
            {
                throw new InvalidDataException($"Unexpected or duplicate release project '{project}'.");
            }
        }

        if (expected.Count != 0)
        {
            throw new InvalidDataException($"Missing release projects: {string.Join(", ", expected)}.");
        }
    }

    /// <summary>Requires one nonempty package and symbol archive per ID, with no other files.</summary>
    /// <param name="directory">Artifact root.</param>
    /// <param name="version">Expected release version.</param>
    /// <exception cref="InvalidDataException">The artifact set is incomplete or unexpected.</exception>
    internal static void Validate(string directory, string version)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in Ids)
        {
            _ = missing.Add($"{id}.{version}.nupkg");
            _ = missing.Add($"{id}.{version}.snupkg");
        }

        foreach (var file in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if (file is not FileInfo { Length: > 0 } || !missing.Remove(file.Name))
            {
                throw new InvalidDataException($"Unexpected or empty release artifact '{file.Name}'.");
            }
        }

        if (missing.Count != 0)
        {
            throw new InvalidDataException($"Missing release artifacts: {string.Join(", ", missing)}.");
        }
    }

    /// <summary>Validates libraries whose sole project dependency is the engine.</summary>
    /// <param name="id">Release package ID.</param>
    /// <returns>The core project reference.</returns>
    /// <exception cref="InvalidDataException">The ID is unknown.</exception>
    private static string[] CoreDependencies(string? id) => id switch
    {
        Relational or Avro or "ReactiveDB.Http" or "ReactiveDB.Excel" or "ReactiveDB.Orc"
            or "ReactiveDB.DeltaLake" or "ReactiveDB.Paged" or "ReactiveDB.Browser" or "ReactiveDB.Sync" => [Core],
        _ => throw new InvalidDataException($"Unclassified release package '{id}'."),
    };
}
