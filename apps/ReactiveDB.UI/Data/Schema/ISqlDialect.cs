// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes SQL for one kind of source, so that no other code assembles names, literals or definitions.</summary>
internal interface ISqlDialect
{
    /// <summary>Gets the schema features that forms can offer.</summary>
    DialectFeatures Features { get; }

    /// <summary>Gets the types offered by forms, most common first.</summary>
    IReadOnlyList<string> Types { get; }

    /// <summary>Gets the statements that undo an unfinished script and restore the connection that ran it. Run each one alone and ignore its failure.</summary>
    IReadOnlyList<string> Recovery => [];

    /// <summary>Formats a relation name with the qualification it needs.</summary>
    /// <param name="relation">Table or view.</param>
    /// <returns>The SQL name.</returns>
    string Relation(CatalogItem relation);

    /// <summary>Formats a name where it is declared or assigned, such as in CREATE TABLE and UPDATE SET.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    /// <exception cref="ArgumentException">The source cannot store the name.</exception>
    string Declared(string name);

    /// <summary>Formats a column where it is read, such as in WHERE and ORDER BY.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    string Column(string name);

    /// <summary>Formats a column in the list of a SELECT statement whose rows are shown and compared. The result keeps the name of the column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The name, or a conversion to text for a type that the driver cannot read.</returns>
    string Shown(ColumnModel column) => Column(column.Name);

    /// <summary>Formats a value.</summary>
    /// <param name="value">CLR value, or null.</param>
    /// <param name="type">Declared column type, or null when unknown.</param>
    /// <returns>The SQL literal.</returns>
    string Literal(object? value, string? type = null);

    /// <summary>Reads rows with filters, order and paging.</summary>
    /// <param name="query">Rows to read.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <returns>A statement without a trailing semicolon.</returns>
    string Select(TableQuery query, long offset = 0, int count = 0);

    /// <summary>Counts the rows of a read.</summary>
    /// <param name="query">Rows to count.</param>
    /// <returns>A statement that returns one number.</returns>
    string Count(TableQuery query);

    /// <summary>Creates a table with its keys, checks, references and indexes, or a view.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>Ordered statements.</returns>
    /// <exception cref="ArgumentException">The definition needs a feature the source does not have.</exception>
    IReadOnlyList<DesignStep> Create(TableModel table);

    /// <summary>Creates a schema, sequence, routine or trigger.</summary>
    /// <param name="entry">Definition.</param>
    /// <returns>Ordered statements.</returns>
    /// <exception cref="ArgumentException">The source cannot create the entry.</exception>
    IReadOnlyList<DesignStep> Create(SchemaObject entry);

    /// <summary>Lists what differs between two definitions of a table by the rules of the source, which know the spellings that mean the same.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered changes, empty when nothing differs.</returns>
    /// <exception cref="ArgumentException">The source cannot change the first definition into the second one.</exception>
    IReadOnlyList<TableChange> Compare(TableModel before, TableModel after);

    /// <summary>Changes a table or view to match a new definition. <see cref="ColumnModel.Original"/> tells a rename from a replacement.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered statements, empty when nothing differs.</returns>
    /// <exception cref="ArgumentException">The definition needs a feature the source does not have.</exception>
    IReadOnlyList<DesignStep> Alter(TableModel before, TableModel after);

    /// <summary>Changes a schema, sequence, routine or trigger.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered statements, empty when nothing differs.</returns>
    /// <exception cref="ArgumentException">The source cannot make the change.</exception>
    IReadOnlyList<DesignStep> Alter(SchemaObject before, SchemaObject after);

    /// <summary>Changes the descriptions of a table and its columns. The other parts of both definitions are ignored.</summary>
    /// <param name="before">Stored definition, or null when <see cref="Create(TableModel)"/> has just created the table.</param>
    /// <param name="after">Requested definition.</param>
    /// <returns>Ordered statements that run after the table has its new structure, empty when nothing differs or the source has no descriptions.</returns>
    IReadOnlyList<DesignStep> Describe(TableModel? before, TableModel after) => [];

    /// <summary>Removes a catalog entry.</summary>
    /// <param name="item">Entry of any kind. Parts of a table name it as their owner.</param>
    /// <returns>The statement.</returns>
    /// <exception cref="ArgumentException">The source cannot remove the entry.</exception>
    DesignStep Drop(CatalogItem item);

    /// <summary>Joins steps into one script that can be run as a whole, in a transaction when the source can roll schema changes back.</summary>
    /// <param name="steps">Ordered steps.</param>
    /// <returns>The script, empty when there are no steps.</returns>
    string Script(IReadOnlyList<DesignStep> steps) => DesignScript.Standard.Join(steps, (Features & DialectFeatures.TransactionalDesign) != 0);
}
