// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Creates and changes the sequences, functions and schemas of the ReactiveDB engine, and removes entries of any kind.</summary>
internal static class NativeObjects
{
    /// <summary>Statement that adds an entry.</summary>
    private const string Create = "CREATE";

    /// <summary>Statement that adds or replaces an entry.</summary>
    private const string Replace = "CREATE OR REPLACE";

    /// <summary>Writes an entry.</summary>
    /// <param name="entry">Definition.</param>
    /// <param name="verb">Statement to use.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    internal static DesignStep Write(SchemaObject entry, string verb = Create)
    {
        var item = entry.Item;
        var action = verb is Create ? "Create" : "Change";
        var name = NativeNames.Declared(item.Name);
        return item.Kind switch
        {
            CatalogKind.Schema => new($"{Create} SCHEMA {NativeTables.Schema(item)}", $"{action} schema {name}"),
            CatalogKind.Sequence => new($"{verb} SEQUENCE {name}{Options(entry.Sequence ?? new())}", $"{action} sequence {name}"),
            CatalogKind.Routine => new($"{verb} MACRO {NativeNames.Relation(item)}{Function(entry.Routine)}", $"{action} function {name}"),
            _ => throw new ArgumentException($"ReactiveDB has no entries of the kind {DesignText.Kind(item)}."),
        };
    }

    /// <summary>Changes an entry. Another name creates a new entry and removes the old one.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    internal static IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after)
    {
        var isRenamed = NativeNames.Relation(before.Item) != NativeNames.Relation(after.Item);
        if (after.Item.Kind is CatalogKind.Schema)
        {
            return isRenamed ? throw new ArgumentException("ReactiveDB cannot rename a schema. Create another one and move the tables into it.") : [];
        }

        if (isRenamed)
        {
            return [Write(after), Drop(before.Item)];
        }

        var isSame = before.Sequence == after.Sequence && Function(before.Routine, true) == Function(after.Routine, true);
        if (isSame)
        {
            return [];
        }

        var step = Write(after, Replace);
        return after.Sequence is { } sequence && after.Item.Kind is CatalogKind.Sequence
            ? [step with { Summary = string.Create(CultureInfo.InvariantCulture, $"{step.Summary}, which starts again at {sequence.Start}"), LosesData = true }]
            : [step];
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentException">The engine cannot remove the entry.</exception>
    internal static DesignStep Drop(CatalogItem item)
    {
        var name = item.Name;
        return item.Kind switch
        {
            CatalogKind.Table => new($"DROP TABLE {NativeNames.Relation(item)}", DesignText.Drop(item), LosesData: true),
            CatalogKind.View => new($"DROP VIEW {NativeNames.Relation(item)}", DesignText.Drop(item)),
            CatalogKind.Index => new($"DROP INDEX {name}", DesignText.Drop(item)),
            CatalogKind.Sequence => new($"DROP SEQUENCE {name}", DesignText.Drop(item), LosesData: true),
            CatalogKind.Routine => new($"DROP MACRO {NativeNames.Relation(item)}", DesignText.Drop(item)),
            CatalogKind.Schema => new($"DROP SCHEMA {NativeTables.Schema(item)} CASCADE", DesignText.Drop(item), LosesData: true),
            CatalogKind.Database => new($"DETACH {name}", $"Detach database {name}"),
            CatalogKind.Column => new($"ALTER TABLE {Owner(item)} DROP COLUMN {name}", DesignText.Drop(item), true, true),
            CatalogKind.Key when !NativeNames.IsGenerated(name, item.Owner ?? string.Empty) => new($"ALTER TABLE {Owner(item)} DROP CONSTRAINT {name}", DesignText.Drop(item), true),
            CatalogKind.Key or CatalogKind.ForeignKey or CatalogKind.Check =>
                throw new ArgumentException($"This {DesignText.Kind(item)} has no name in the database. Open the design of {item.Owner} to remove it."),
            _ => throw new ArgumentException($"{name} cannot be removed."),
        };
    }

    /// <summary>Names the table that owns an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The SQL name.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Owner(CatalogItem item) =>
        NativeNames.Relation(new(CatalogKind.Table, item.Owner ?? throw new ArgumentException($"The table of {item.Name} is unknown."), item.Schema, Database: item.Database));

    /// <summary>Writes the options of a sequence that differ from the defaults.</summary>
    /// <param name="sequence">Sequence.</param>
    /// <returns>The clauses.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private static string Options(SequenceModel sequence)
    {
        if (sequence.Increment == 0)
        {
            throw new ArgumentException("The difference between values cannot be zero.");
        }

        var text = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $" START {sequence.Start} INCREMENT BY {sequence.Increment}"));
        if (sequence.Minimum is { } minimum)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" MINVALUE {minimum}");
        }

        if (sequence.Maximum is { } maximum)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" MAXVALUE {maximum}");
        }

        return sequence.Cycles ? text.Append(" CYCLE").ToString() : text.ToString();
    }

    /// <summary>Writes the parameters and body of a function.</summary>
    /// <param name="routine">Function, or null.</param>
    /// <param name="isOptional">Whether a missing function is accepted.</param>
    /// <returns>The clauses.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private static string Function(RoutineModel? routine, bool isOptional = false)
    {
        if (routine is null || string.IsNullOrWhiteSpace(routine.Body))
        {
            return isOptional ? string.Empty : throw new ArgumentException("Enter the expression of the function.");
        }

        var parameters = SqlList.Join(routine.Parameters, static parameter =>
        {
            var type = string.IsNullOrWhiteSpace(parameter.Type) ? string.Empty : $" {NativeTypes.Declared(parameter.Type)}";
            var value = string.IsNullOrWhiteSpace(parameter.Default) ? string.Empty : $" := {parameter.Default.Trim()}";
            return $"{NativeNames.Declared(parameter.Name)}{type}{value}";
        });
        return $"({parameters}) AS {(routine.ReturnsRows ? "TABLE " : string.Empty)}{routine.Body.Trim().TrimEnd(';')}";
    }
}
