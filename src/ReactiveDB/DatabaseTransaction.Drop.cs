// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Plans SQL relation drops against the complete staged catalog.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Separates macro keys from relation keys in the reverse dependency graph.</summary>
    private const char MacroPrefix = '\0';

    /// <summary>Visits reachable objects in stable breadth-first order.</summary>
    /// <param name="name">Root key.</param>
    /// <param name="edges">Direct dependents.</param>
    /// <returns>Unique keys.</returns>
    private static List<string> Closure(string name, Dictionary<string, SortedSet<string>> edges)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name };
        var result = new List<string> { name };
        for (var index = 0; index < result.Count; index++)
        {
            if (edges.TryGetValue(result[index], out var dependents))
            {
                foreach (var dependent in dependents)
                {
                    if (visited.Add(dependent))
                    {
                        result.Add(dependent);
                    }
                }
            }
        }

        return result;
    }

    /// <summary>Prepares all dependent changes before staging any of them.</summary>
    /// <param name="name">Resolved table or view key.</param>
    /// <param name="cascade">Whether dependent definitions may be removed.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">A restricted drop has a dependent.</exception>
    private void DropRelation(string name, bool cascade, CancellationToken token)
    {
        var removals = DependentDefinitions(name, token);
        if (!cascade)
        {
            if (removals.Count > 1)
            {
                throw new InvalidOperationException($"Cannot drop '{SqlSchemaNames.Display(name)}' because other definitions depend on it.");
            }

            Drop(name);
            return;
        }

        var changes = DetachReferences(name, token);
        token.ThrowIfCancellationRequested();
        Relations = Relations.RemoveAll(relation => relation.Parent.Equals(name, StringComparison.OrdinalIgnoreCase));
        foreach (var change in changes)
        {
            _writes[change.Key] = change.Value;
        }

        for (var index = removals.Count - 1; index >= 0; index--)
        {
            var key = removals[index];
            if (key[0] == MacroPrefix)
            {
                var macro = key[1..];
                var temporary = SqlSchemaNames.IsTemporary(macro);
                DropMacro(temporary ? SqlSchemaNames.Split(macro).Name : macro, temporary, false);
            }
            else
            {
                Drop(key);
            }
        }
    }

    /// <summary>Traverses reverse edges once, including cycles and shared descendants.</summary>
    /// <param name="name">Root key.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Stable discovery order, beginning with the root.</returns>
    private List<string> DependentDefinitions(string name, CancellationToken token)
    {
        var scope = NameScope();
        var edges = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        var macros = new Dictionary<SqlMacro, string>(ReferenceEqualityComparer.Instance);
        foreach (var pair in _definitions.Macros)
        {
            macros.Add(pair.Value, MacroPrefix + pair.Key);
        }

        foreach (var pair in _definitions.TemporaryMacros)
        {
            macros.Add(pair.Value, MacroPrefix + SqlSchemaNames.TemporaryPrefix + pair.Key);
        }

        foreach (var (key, type) in _definitions.Types)
        {
            foreach (var dependency in type.Dependencies)
            {
                AddEdge(TypePrefix + dependency, TypePrefix + key);
            }
        }

        foreach (var (key, entry) in _originals.SetItems(_writes))
        {
            if (entry is SqlView view)
            {
                Scan(key, view.Definition, true);
            }
            else if (entry is SqlTable table)
            {
                foreach (var column in table.Layout.Columns)
                {
                    TypeDependencies(column.TypeName, true, source => AddEdge(source, key));
                }

                Scan(key, table.Layout.Declaration, false);
            }
        }

        ScanDropMacros(macros, Scan, AddEdge);

        return Closure(name, edges);

        void Scan(string owner, string text, bool bound)
        {
            token.ThrowIfCancellationRequested();
            TypeDependencies(text, false, source => AddEdge(source, owner));
            new SqlNameBinder(text, scope, null).Dependencies(bound, Add, macro => Add(macros[macro]));

            void Add(string source) => AddEdge(source, owner);
        }

        void AddEdge(string source, string owner)
        {
            ref var dependents = ref CollectionsMarshal.GetValueRefOrAddDefault(edges, source, out _);
            dependents ??= new(StringComparer.OrdinalIgnoreCase);
            _ = dependents.Add(owner);
        }
    }

    /// <summary>Scans stored macro bodies, signature types and defaults.</summary>
    /// <param name="macros">Macro catalog keys.</param>
    /// <param name="scan">SQL dependency scanner.</param>
    /// <param name="addEdge">Dependency edge receiver.</param>
    private void ScanDropMacros(Dictionary<SqlMacro, string> macros, Action<string, string, bool> scan, Action<string, string> addEdge)
    {
        foreach (var (macro, key) in macros)
        {
            ScanMacro(macro, key);
        }

        void ScanMacro(SqlMacro macro, string key)
        {
            foreach (var signature in macro.Signatures)
            {
                scan(key, signature.Body, false);
                ScanTypes(signature.Types, key);

                foreach (var expression in signature.Defaults)
                {
                    scan(key, expression, false);
                }
            }
        }

        void ScanTypes(string?[]? types, string key)
        {
            if (types is null)
            {
                return;
            }

            foreach (var type in types)
            {
                if (type is not null)
                {
                    TypeDependencies(type, true, source => addEdge(source, key));
                }
            }
        }
    }

    /// <summary>Detaches only constraints that reference the removed parent.</summary>
    /// <param name="name">Parent key.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rebound children with unchanged data.</returns>
    private Dictionary<string, SqlTable> DetachReferences(string name, CancellationToken token)
    {
        var changes = new Dictionary<string, SqlTable>(StringComparer.OrdinalIgnoreCase);
        foreach (var relation in Relations)
        {
            if (!relation.Parent.Equals(name, StringComparison.OrdinalIgnoreCase)
                || relation.Child.Equals(name, StringComparison.OrdinalIgnoreCase)
                || changes.ContainsKey(relation.Child))
            {
                continue;
            }

            var child = Parent(relation.Child);
            changes.Add(relation.Child, SqlSchemaChange.Build(child, new(name, this), false, token));
        }

        return changes;
    }
}
