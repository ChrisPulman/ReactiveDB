// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>The values that a declared type can hold, used to tell a harmless type change from one that loses data.</summary>
/// <param name="Family">Kind of values.</param>
/// <param name="Size">Bits of a number, digits of an exact number, fraction digits of a time or length of text.</param>
/// <param name="Scale">Digits after the decimal point.</param>
internal readonly record struct TypeShape(TypeFamily Family, int Size = int.MaxValue, int Scale = 0)
{
    /// <summary>Bits of a whole number that every double holds exactly.</summary>
    private const int DoubleBits = 53;

    /// <summary>Bits of a whole number that every float holds exactly.</summary>
    private const int FloatBits = 24;

    /// <summary>Digits after the decimal point when a type does not limit them.</summary>
    private const int AnyScale = int.MaxValue / 2;

    /// <summary>Bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Bits of a small number.</summary>
    private const int ShortBits = 16;

    /// <summary>Bits of a medium number.</summary>
    private const int MediumBits = 24;

    /// <summary>Bits of an ordinary number.</summary>
    private const int IntegerBits = 32;

    /// <summary>Bits of a large number.</summary>
    private const int LongBits = 64;

    /// <summary>Bits of the largest number.</summary>
    private const int HugeBits = 128;

    /// <summary>Known type names without their arguments.</summary>
    private static readonly FrozenDictionary<string, TypeShape> Known = new Dictionary<string, TypeShape>
    {
        ["tinyint"] = new(TypeFamily.Integer, ByteBits),
        ["utinyint"] = new(TypeFamily.Integer, ByteBits),
        ["smallint"] = new(TypeFamily.Integer, ShortBits),
        ["usmallint"] = new(TypeFamily.Integer, ShortBits),
        ["mediumint"] = new(TypeFamily.Integer, MediumBits),
        ["int"] = new(TypeFamily.Integer, IntegerBits),
        ["integer"] = new(TypeFamily.Integer, IntegerBits),
        ["uinteger"] = new(TypeFamily.Integer, IntegerBits),
        ["bigint"] = new(TypeFamily.Integer, LongBits),
        ["ubigint"] = new(TypeFamily.Integer, LongBits),
        ["hugeint"] = new(TypeFamily.Integer, HugeBits),
        ["uhugeint"] = new(TypeFamily.Integer, HugeBits),
        ["year"] = new(TypeFamily.Integer, ShortBits),
        ["decimal"] = new(TypeFamily.Decimal, Scale: AnyScale),
        ["numeric"] = new(TypeFamily.Decimal, Scale: AnyScale),
        ["bignum"] = new(TypeFamily.Decimal),
        ["money"] = new(TypeFamily.Decimal, 19, 4),
        ["smallmoney"] = new(TypeFamily.Decimal, 10, 4),
        ["float"] = new(TypeFamily.Real, FloatBits),
        ["real"] = new(TypeFamily.Real, FloatBits),
        ["double"] = new(TypeFamily.Real, DoubleBits),
        ["double precision"] = new(TypeFamily.Real, DoubleBits),
        ["boolean"] = new(TypeFamily.Boolean),
        ["bit"] = new(TypeFamily.Boolean),
        ["text"] = new(TypeFamily.Text),
        ["tinytext"] = new(TypeFamily.Text, byte.MaxValue),
        ["mediumtext"] = new(TypeFamily.Text),
        ["longtext"] = new(TypeFamily.Text),
        ["ntext"] = new(TypeFamily.Text),
        ["char"] = new(TypeFamily.Text),
        ["nchar"] = new(TypeFamily.Text),
        ["character"] = new(TypeFamily.Text),
        ["varchar"] = new(TypeFamily.Text),
        ["nvarchar"] = new(TypeFamily.Text),
        ["character varying"] = new(TypeFamily.Text),
        ["citext"] = new(TypeFamily.Text),
        ["date"] = new(TypeFamily.Date),
        ["time"] = new(TypeFamily.Time),
        ["time without time zone"] = new(TypeFamily.Time),
        ["datetime"] = new(TypeFamily.Timestamp),
        ["datetime2"] = new(TypeFamily.Timestamp),
        ["smalldatetime"] = new(TypeFamily.Timestamp, 0),
        ["timestamp"] = new(TypeFamily.Timestamp),
        ["timestamp without time zone"] = new(TypeFamily.Timestamp),
        ["timestamp with time zone"] = new(TypeFamily.Instant),
        ["timestamptz"] = new(TypeFamily.Instant),
        ["datetimeoffset"] = new(TypeFamily.Instant),
        ["blob"] = new(TypeFamily.Binary),
        ["mediumblob"] = new(TypeFamily.Binary),
        ["longblob"] = new(TypeFamily.Binary),
        ["bytea"] = new(TypeFamily.Binary),
        ["binary"] = new(TypeFamily.Binary),
        ["varbinary"] = new(TypeFamily.Binary),
        ["image"] = new(TypeFamily.Binary),
        [ColumnModel.RowVersion] = new(TypeFamily.Binary),
        ["uuid"] = new(TypeFamily.Identifier),
        ["uniqueidentifier"] = new(TypeFamily.Identifier),
        ["json"] = new(TypeFamily.Json),
        ["jsonb"] = new(TypeFamily.Json),
    }.ToFrozenDictionary();

    /// <summary>Reads the shape of a type.</summary>
    /// <param name="type">Separated type.</param>
    /// <returns>The shape.</returns>
    internal static TypeShape Of(TypeText type)
    {
        var name = type.Name.EndsWith(" unsigned", StringComparison.Ordinal) ? type.Name[..^" unsigned".Length] : type.Name;
        if (!Known.TryGetValue(name, out var shape) || type.Arguments.Length == 0 || shape.Family is TypeFamily.Integer or TypeFamily.Real)
        {
            return shape.Family is TypeFamily.Other ? new(TypeFamily.Other) : shape;
        }

        var arguments = type.Arguments.Split(',');
        if (!int.TryParse(arguments[0], CultureInfo.InvariantCulture, out var size))
        {
            return shape;
        }

        var scale = arguments.Length > 1 && int.TryParse(arguments[1], CultureInfo.InvariantCulture, out var digits) ? digits : 0;
        return shape with { Size = size, Scale = scale };
    }

    /// <summary>Reports whether values can change or disappear without an error when a column gets another type.</summary>
    /// <param name="target">Requested type.</param>
    /// <returns>Whether stored values can be lost.</returns>
    internal bool Loses(TypeShape target) => Family switch
    {
        TypeFamily.Other => target != this,
        TypeFamily.Binary => target.Family is not TypeFamily.Binary,
        _ when target.Family is TypeFamily.Text => false,
        _ when target.Family != Family => !Widens(target),
        TypeFamily.Decimal => target.Scale < Scale,
        TypeFamily.Real or TypeFamily.Time or TypeFamily.Timestamp or TypeFamily.Instant => target.Size < Size,
        _ => false,
    };

    /// <summary>Reports whether text only gets longer, which needs no copy of the rows.</summary>
    /// <param name="target">Requested type.</param>
    /// <returns>Whether every stored text fits.</returns>
    internal bool OnlyWidens(TypeShape target) => Family is TypeFamily.Text && target.Family is TypeFamily.Text && target.Size >= Size;

    /// <summary>Reports whether two types can be the two sides of a reference.</summary>
    /// <param name="other">Other type.</param>
    /// <returns>Whether both hold the same kind of values.</returns>
    internal bool Refers(TypeShape other) => Family == other.Family && (Family is TypeFamily.Text || this == other);

    /// <summary>Reports whether another kind of type holds every value.</summary>
    /// <param name="target">Requested type.</param>
    /// <returns>Whether nothing is lost.</returns>
    private bool Widens(TypeShape target) => Family switch
    {
        TypeFamily.Integer => target.Family is TypeFamily.Decimal || (target.Family is TypeFamily.Real && target.Size > Size),
        TypeFamily.Boolean => target.Family is TypeFamily.Integer,
        TypeFamily.Date => target.Family is TypeFamily.Timestamp or TypeFamily.Instant,
        TypeFamily.Timestamp => target.Family is TypeFamily.Instant && target.Size >= Size,
        _ => false,
    };
}
