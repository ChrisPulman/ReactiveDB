// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks spatial route function binding and validation.</summary>
public sealed class SqlSpatialRoutesTests
{
    /// <summary>Lower test value.</summary>
    private const double Lower = 0.2;

    /// <summary>Upper test value.</summary>
    private const double Upper = 0.8;

    /// <summary>Located test value.</summary>
    private const double Located = 0.3;

    /// <summary>Half test value.</summary>
    private const double Half = 0.5;

    /// <summary>Below test value.</summary>
    private const double Below = -0.1;

    /// <summary>Above test value.</summary>
    private const double Above = 1.1;

    /// <summary>PathText test value.</summary>
    private const string PathText = "LINESTRING (0 0, 10 0)";

    /// <summary>PointText test value.</summary>
    private const string PointText = "POINT (3 2)";

    /// <summary>InvalidText test value.</summary>
    private const string InvalidText = "invalid";

    /// <summary>Interpolation function name.</summary>
    private const string Interpolate = "ST_LINEINTERPOLATEPOINT";

    /// <summary>Substring function name.</summary>
    private const string Substring = "ST_LINESUBSTRING";

    /// <summary>Location function name.</summary>
    private const string Locate = "ST_LINELOCATEPOINT";

    /// <summary>Checks valid calls through the binder.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidCalls()
    {
        var line = WktGeometry.Parse(PathText, CancellationToken.None);
        var point = WktGeometry.Parse(PointText, CancellationToken.None);
        var interpolated = SqlSpatialRoutes.Bind<object>("st_lineinterpolatepoint", [_ => line, static _ => Half])!(new());
        await Assert.That(WktGeometry.Format((ManagedGeometry)interpolated!, CancellationToken.None)).IsEqualTo("POINT (5 0)");
        var substring = SqlSpatialRoutes.Bind<object>("st_linesubstring", [_ => line, static _ => Lower, static _ => Upper])!(new());
        await Assert.That(WktGeometry.Format((ManagedGeometry)substring!, CancellationToken.None)).IsEqualTo("LINESTRING (2 0, 8 0)");
        await Assert.That(SqlSpatialRoutes.Bind<object>("st_linelocatepoint", [_ => line, _ => point])!(new())).IsEqualTo(Located);
    }

    /// <summary>Checks names, argument counts, and null propagation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindingValidation()
    {
        await Assert.That(SqlSpatialRoutes.Bind<object>("unrelated", [])).IsNull();
        await Assert.That(static () => SqlSpatialRoutes.Bind<object>(null!, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlSpatialRoutes.Bind<object>(Interpolate, null!)).Throws<ArgumentNullException>();
        var line = WktGeometry.Parse(PathText, CancellationToken.None);
        var point = WktGeometry.Parse(PointText, CancellationToken.None);
        foreach (var name in new[] { Interpolate, Substring, Locate })
        {
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(name, [])).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(name, [_ => line])).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(name, [_ => line, static _ => Lower, static _ => Upper, static _ => 1.0])).Throws<FormatException>();
            object operand = name == Locate ? point : Half;
            object[] values = name == Substring ? [line, Lower, Upper] : [line, operand];
            for (var index = 0; index < values.Length; index++)
            {
                var arguments = new List<Func<object, object?>>();
                foreach (var value in values)
                {
                    arguments.Add(_ => value);
                }

                arguments[index] = static _ => null;
                await Assert.That(SqlSpatialRoutes.Bind(name, arguments)!(new())).IsNull();
                arguments[index] = null!;
                await Assert.That(() => SqlSpatialRoutes.Bind(name, arguments)).Throws<FormatException>();
            }
        }

        await Assert.That(() => SqlSpatialRoutes.Bind<object>(Interpolate, [_ => line, static _ => Lower, static _ => Upper])).Throws<FormatException>();
        await Assert.That(() => SqlSpatialRoutes.Bind<object>(Locate, [_ => line, _ => point, _ => point])).Throws<FormatException>();
        await Assert.That(() => SqlSpatialRoutes.Bind<object>(Substring, [_ => line, static _ => Lower])).Throws<FormatException>();
    }

    /// <summary>Checks operand types and fraction ranges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OperandValidation()
    {
        var line = WktGeometry.Parse(PathText, CancellationToken.None);
        var point = WktGeometry.Parse(PointText, CancellationToken.None);
        foreach (var invalid in new object[] { InvalidText, point, double.NaN, double.PositiveInfinity, double.NegativeInfinity, Below, Above })
        {
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Interpolate, [_ => line, _ => invalid])!(new())).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Substring, [_ => line, _ => invalid, static _ => Upper])!(new())).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Substring, [_ => line, static _ => Lower, _ => invalid])!(new())).Throws<FormatException>();
        }

        foreach (var invalid in new object[] { InvalidText, point, 1.0 })
        {
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Interpolate, [_ => invalid, static _ => Half])!(new())).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Substring, [_ => invalid, static _ => Lower, static _ => Upper])!(new())).Throws<FormatException>();
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Locate, [_ => invalid, _ => point])!(new())).Throws<FormatException>();
        }

        foreach (var invalid in new object[] { InvalidText, line, Half })
        {
            await Assert.That(() => SqlSpatialRoutes.Bind<object>(Locate, [_ => line, _ => invalid])!(new())).Throws<FormatException>();
        }

        await Assert.That(() => SqlSpatialRoutes.Bind<object>(Substring, [_ => line, static _ => Upper, static _ => Lower])!(new())).Throws<FormatException>();
    }
}
