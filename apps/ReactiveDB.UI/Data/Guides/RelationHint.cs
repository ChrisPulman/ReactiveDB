// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A table that can be added to a question, with the columns that connect it.</summary>
/// <param name="Table">Table with its links.</param>
/// <param name="IsDeclared">Whether the database declares the relation, instead of only having matching names.</param>
internal sealed record RelationHint(QuestionTable Table, bool IsDeclared)
{
    /// <summary>Gets the columns that connect the table.</summary>
    internal string Detail
    {
        get
        {
            var link = Table.Links[0];
            return $"{link.Left.Table}.{link.Left.Name} = {Table.Name}.{link.Column}";
        }
    }
}
