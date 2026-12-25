// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>A column of another source as the combined sources offer it.</summary>
/// <param name="Name">Name in queries.</param>
/// <param name="Origin">Column in its own source.</param>
/// <param name="Family">Kind of values in its own source.</param>
/// <param name="Slot">Type in which its values reach the engine.</param>
/// <param name="Type">Type in queries.</param>
internal sealed record HubColumn(string Name, ColumnModel Origin, TypeFamily Family, HubSlot Slot, string Type)
{
    /// <summary>Type of text.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Text of a month or day that MySQL stores as missing.</summary>
    private const string MissingPart = "-00";

    /// <summary>Type of binary values.</summary>
    private const string BinaryType = "BLOB";

    /// <summary>Largest number of bits that a whole number of the engine holds.</summary>
    private const int WholeBits = 64;

    /// <summary>Other spellings of types, of which there are none, because every source has its own.</summary>
    private static readonly FrozenDictionary<string, string> Aliases = FrozenDictionary<string, string>.Empty;

    /// <summary>Gets a value indicating whether the engine converts the text of a value.</summary>
    internal bool IsConverted => Slot is HubSlot.Text && Type != TextType;

    /// <summary>Creates the columns of a table with names that need no quotes.</summary>
    /// <param name="columns">Columns in their own source.</param>
    /// <param name="isMySql">Whether the source is MySQL or MariaDB, whose times can be longer than a day.</param>
    /// <returns>Columns in the same order.</returns>
    internal static HubColumn[] Create(IReadOnlyList<ColumnModel> columns, bool isMySql)
    {
        var used = new HashSet<string>(columns.Count, StringComparer.OrdinalIgnoreCase);
        var result = new HubColumn[columns.Count];
        for (var index = 0; index < result.Length; index++)
        {
            var column = columns[index];
            var first = IsPlain(column.Name) ? column.Name : SqlName.Simple(column.Name, $"column{index + 1}");
            var name = first;
            for (var number = 2; !used.Add(name); number++)
            {
                name = $"{first}_{number.ToString(CultureInfo.InvariantCulture)}";
            }

            var shape = TypeShape.Of(TypeText.Parse(column.Type, Aliases));
            var (slot, type) = Map(shape, column.Type);
            result[index] = new(name, column, shape.Family, slot, isMySql && shape.Family is TypeFamily.Time ? TextType : type);
        }

        return result;
    }

    /// <summary>Converts a value of the source to the type that the engine expects.</summary>
    /// <param name="value">Value of the source.</param>
    /// <returns>The converted value.</returns>
    /// <exception cref="FormatException">The value does not fit the declared type of the column.</exception>
    internal object? Convert(object? value)
    {
        if (value is null or DBNull)
        {
            return null;
        }

        try
        {
            return Slot switch
            {
                HubSlot.Whole => value as long? ?? System.Convert.ToInt64(value, CultureInfo.InvariantCulture),
                HubSlot.Real => value is Half half ? (double)half : System.Convert.ToDouble(value, CultureInfo.InvariantCulture),
                HubSlot.Exact => Exact(value),
                HubSlot.Flag => System.Convert.ToBoolean(value, CultureInfo.InvariantCulture),
                _ => Text(value),
            };
        }
        catch (Exception error) when (error is FormatException or InvalidCastException or OverflowException)
        {
            throw new FormatException($"The column {Origin.Name} contains '{CellText.Preview(value)}', which does not fit its type {Origin.Type}.", error);
        }
    }

    /// <summary>Writes the expression that turns the received value into its type.</summary>
    /// <param name="source">Name of the received value.</param>
    /// <returns>SQL expression.</returns>
    internal string Read(string source) => Type switch
    {
        BinaryType => $"unhex({source})",
        _ when IsConverted => $"CAST({source} AS {Type})",
        _ => source,
    };

    /// <summary>Reports whether a name can be used in every statement as it is.</summary>
    /// <param name="name">Name in its own source.</param>
    /// <returns>Whether the engine accepts it without quotes.</returns>
    private static bool IsPlain(string name)
    {
        foreach (var character in name)
        {
            if (!char.IsLetterOrDigit(character) && character is not '_')
            {
                return false;
            }
        }

        return name.Length != 0 && !char.IsDigit(name[0]);
    }

    /// <summary>Selects how values of a column reach the engine.</summary>
    /// <param name="shape">Values of the declared type.</param>
    /// <param name="declared">Declared type.</param>
    /// <returns>Type of the received values and type in queries.</returns>
    private static (HubSlot Slot, string Type) Map(TypeShape shape, string declared)
    {
        var isLarge = shape.Size > WholeBits || declared.Contains("unsigned", StringComparison.OrdinalIgnoreCase) || declared.StartsWith("ubig", StringComparison.OrdinalIgnoreCase);
        return shape.Family switch
        {
            TypeFamily.Integer when shape.Size >= WholeBits && isLarge => (HubSlot.Exact, "DECIMAL"),
            TypeFamily.Integer => (HubSlot.Whole, "BIGINT"),
            TypeFamily.Decimal => (HubSlot.Exact, "DECIMAL"),
            TypeFamily.Real => (HubSlot.Real, "DOUBLE"),
            TypeFamily.Boolean when shape.Size is 1 or int.MaxValue => (HubSlot.Flag, "BOOLEAN"),
            TypeFamily.Date => (HubSlot.Text, "DATE"),
            TypeFamily.Time => (HubSlot.Text, "TIME"),
            TypeFamily.Timestamp => (HubSlot.Text, "TIMESTAMP"),
            TypeFamily.Instant => (HubSlot.Text, "TIMESTAMPTZ"),
            TypeFamily.Identifier => (HubSlot.Text, "UUID"),
            TypeFamily.Binary => (HubSlot.Text, BinaryType),
            _ => (HubSlot.Text, TextType),
        };
    }

    /// <summary>Converts an exact number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>The same number.</returns>
    private static decimal Exact(object value) => value switch
    {
        decimal number => number,
        BigInteger number => (decimal)number,
        Int128 number => (decimal)number,
        UInt128 number => (decimal)number,
        _ => System.Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };

    /// <summary>Writes a value as text.</summary>
    /// <param name="value">Value of the source.</param>
    /// <returns>The text, or null for a date of MySQL without a month or a day, which no other type can hold.</returns>
    private string? Text(object value)
    {
        var text = value is byte[] bytes ? System.Convert.ToHexString(bytes) : CellText.Format(value);
        return Family is TypeFamily.Date or TypeFamily.Timestamp && text.Contains(MissingPart, StringComparison.Ordinal) ? null : text;
    }
}
