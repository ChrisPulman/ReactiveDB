// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Changes a question on behalf of the list of its parts.</summary>
internal interface IQuestionEditor
{
    /// <summary>Replaces the question.</summary>
    /// <param name="question">Changed question.</param>
    void Change(Question question);

    /// <summary>Starts a question about a table.</summary>
    /// <param name="table">Table or view.</param>
    void Choose(TableModel table);

    /// <summary>Asks which columns of the tables to show.</summary>
    void AddColumns();

    /// <summary>Asks for a total, a calculation or the changes of a column of the answer.</summary>
    /// <param name="index">Position, or -1 for a new one.</param>
    /// <param name="total">Total suggested for a new one.</param>
    void EditField(int index, TotalKind total);

    /// <summary>Asks for a condition.</summary>
    /// <param name="index">Position, or -1 for a new one.</param>
    void EditFilter(int index);

    /// <summary>Asks how to sort the answer.</summary>
    /// <param name="index">Position, or -1 for a new sort key.</param>
    void EditSort(int index);

    /// <summary>Asks for another table and the columns that connect it.</summary>
    void Join();
}
