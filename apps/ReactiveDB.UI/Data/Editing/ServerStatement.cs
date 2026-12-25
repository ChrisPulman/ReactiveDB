// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A statement for a relational source whose values are bound with the types of their columns.</summary>
/// <param name="provider">Relational adapter.</param>
/// <param name="text">Start of the statement.</param>
internal sealed class ServerStatement(ProviderDialect provider, string text)
{
    /// <summary>Statement text.</summary>
    private readonly StringBuilder _text = new(text);

    /// <summary>Values with their columns in marker order.</summary>
    private readonly List<(object Value, ColumnModel Column)> _values = [];

    /// <summary>Appends SQL.</summary>
    /// <param name="sql">Trusted SQL.</param>
    /// <returns>The same statement.</returns>
    internal ServerStatement Append(string sql)
    {
        _ = _text.Append(sql);
        return this;
    }

    /// <summary>Appends a value. A missing value is written into the text, because a parameter without a value has no type.</summary>
    /// <param name="value">Value, or null.</param>
    /// <param name="column">Column that receives the value or is compared with it.</param>
    /// <returns>The same statement.</returns>
    internal ServerStatement AppendValue(object? value, ColumnModel column)
    {
        if (value is null)
        {
            return Append("NULL");
        }

        _values.Add((value, column));
        var marker = Marker(_values.Count - 1);
        return Append(ReferenceEquals(provider, ProviderDialect.SqlServer) ? SqlServerShape.Value(column.Type, value, marker) : marker);
    }

    /// <summary>Copies the statement to a command.</summary>
    /// <param name="command">Command of the adapter.</param>
    internal void Configure(DbCommand command)
    {
        SqlCommandText.Set(command, _text.ToString());
        for (var index = 0; index < _values.Count; index++)
        {
            _ = command.Parameters.Add(ServerParameters.Create(provider, Marker(index), _values[index].Value, _values[index].Column));
        }
    }

    /// <summary>Names a parameter.</summary>
    /// <param name="index">Position.</param>
    /// <returns>The marker.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Marker(int index) => string.Create(CultureInfo.InvariantCulture, $"@p{index}");
}
