// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes the statement that runs a function or procedure.</summary>
internal static class RoutineCall
{
    /// <summary>Mode of parameters that only receive a value.</summary>
    internal const string Input = "IN";

    /// <summary>Mode of parameters that only return a value.</summary>
    internal const string Output = "OUT";

    /// <summary>Mode of the columns that a function returns.</summary>
    private const string Column = "TABLE";

    /// <summary>Text of a missing value.</summary>
    private const string Null = "NULL";

    /// <summary>Lists the parameters that need a value.</summary>
    /// <param name="routine">Function or procedure.</param>
    /// <returns>The parameters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static List<ParameterModel> Inputs(RoutineDetails routine) => DesignEdits.Without(routine.Parameters, static parameter => parameter.Mode is Output or Column);

    /// <summary>Reports whether a function can be run on its own.</summary>
    /// <param name="routine">Function or procedure.</param>
    /// <returns>Whether it is not only for triggers.</returns>
    internal static bool CanRun(RoutineDetails routine) => routine.Returns is not ("trigger" or "event_trigger");

    /// <summary>Writes the statement.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="routine">Function or procedure.</param>
    /// <param name="values">Values as text. An empty text means the default value, or no value when there is no default.</param>
    /// <returns>One or more statements.</returns>
    internal static string Write(ISqlDialect dialect, RoutineDetails routine, Func<ParameterModel, string> values)
    {
        var name = dialect.Relation(routine.Item);
        var isProcedure = DesignText.IsProcedure(routine.Item);
        if (dialect == SqlDialects.Native)
        {
            name = routine.Item.Schema is null or NativeReader.MainSchema ? routine.Item.Name : $"{routine.Item.Schema}.{routine.Item.Name}";
            return Select(name, Named(dialect, routine, values, " := "), routine.Returns is not null);
        }

        if (dialect == SqlDialects.PostgreSql)
        {
            var arguments = Named(dialect, routine, values, " => ");
            return isProcedure ? $"CALL {name}({arguments});" : Select(name, arguments, true);
        }

        if (dialect == SqlDialects.SqlServer)
        {
            return isProcedure ? Execute(dialect, name, routine, values) : Select(name, Ordered(dialect, routine, values, "DEFAULT"), routine.Returns is null or Column);
        }

        return isProcedure ? Call(dialect, name, routine, values) : Select(name, Ordered(dialect, routine, values, Null), false);
    }

    /// <summary>Writes a query for the result of a function.</summary>
    /// <param name="name">Function as SQL text.</param>
    /// <param name="arguments">Arguments.</param>
    /// <param name="returnsRows">Whether it returns rows.</param>
    /// <returns>The query.</returns>
    private static string Select(string name, string arguments, bool returnsRows) => returnsRows ? $"SELECT * FROM {name}({arguments});" : $"SELECT {name}({arguments}) AS result;";

    /// <summary>Writes arguments in their order.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="routine">Function.</param>
    /// <param name="values">Values as text.</param>
    /// <param name="missing">Word for a parameter with a default value.</param>
    /// <returns>The arguments.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Ordered(ISqlDialect dialect, RoutineDetails routine, Func<ParameterModel, string> values, string missing) => SqlList.Join(Inputs(routine), parameter =>
    {
        var empty = parameter.Default is null ? Null : missing;
        return values(parameter) is { Length: > 0 } text ? Literal(dialect, text, parameter.Type) : empty;
    });

    /// <summary>Writes arguments, and names those that follow a left out one.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="routine">Function.</param>
    /// <param name="values">Values as text.</param>
    /// <param name="sign">Sign between a name and its value.</param>
    /// <returns>The arguments.</returns>
    private static string Named(ISqlDialect dialect, RoutineDetails routine, Func<ParameterModel, string> values, string sign)
    {
        // ReactiveDB does not tell which parameters have default values, but it mentions that some may have one.
        var mayHaveDefaults = dialect == SqlDialects.Native && routine.Note is not null;
        var passed = DesignText.IsProcedure(routine.Item) ? routine.Parameters : Inputs(routine);
        var arguments = new List<string>();
        var isNamed = false;
        foreach (var parameter in passed)
        {
            var text = values(parameter);
            if (text.Length == 0 && (mayHaveDefaults || parameter.Default is not null))
            {
                isNamed = true;
                continue;
            }

            var value = text.Length == 0 ? Null : Literal(dialect, text, parameter.Type);
            arguments.Add(isNamed ? $"{dialect.Column(parameter.Name)}{sign}{value}" : value);
        }

        return string.Join(SqlList.Comma, arguments);
    }

    /// <summary>Writes the call of a MySQL procedure, with variables for the values that it returns.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="name">Procedure as SQL text.</param>
    /// <param name="routine">Procedure.</param>
    /// <param name="values">Values as text.</param>
    /// <returns>The statements.</returns>
    private static string Call(ISqlDialect dialect, string name, RoutineDetails routine, Func<ParameterModel, string> values)
    {
        var before = new StringBuilder();
        var returned = new List<string>();
        var arguments = SqlList.Join(routine.Parameters, parameter =>
        {
            var value = values(parameter) is { Length: > 0 } text ? Literal(dialect, text, parameter.Type) : Null;
            if (parameter.Mode is Input)
            {
                return value;
            }

            var variable = $"@{dialect.Column(parameter.Name)}";
            returned.Add($"{variable} AS {dialect.Column(parameter.Name)}");
            _ = before.Append(CultureInfo.InvariantCulture, $"SET {variable} = {value};\n");
            return variable;
        });
        return $"{before}CALL {name}({arguments});{(returned.Count == 0 ? null : $"\nSELECT {string.Join(SqlList.Comma, returned)};")}";
    }

    /// <summary>Writes the call of a SQL Server procedure, with variables for the values that it returns.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="name">Procedure as SQL text.</param>
    /// <param name="routine">Procedure.</param>
    /// <param name="values">Values as text.</param>
    /// <returns>The statements.</returns>
    private static string Execute(ISqlDialect dialect, string name, RoutineDetails routine, Func<ParameterModel, string> values)
    {
        var before = new StringBuilder();
        var arguments = new List<string>();
        var returned = new List<string>();
        foreach (var parameter in routine.Parameters)
        {
            var text = values(parameter);
            var value = text.Length == 0 ? Null : Literal(dialect, text, parameter.Type);
            var variable = $"@{parameter.Name.TrimStart('@')}";
            if (parameter.Mode is not Input)
            {
                _ = before.Append(CultureInfo.InvariantCulture, $"DECLARE {variable} {parameter.Type} = {value};\n");
                arguments.Add($"{variable} = {variable} OUTPUT");
                returned.Add($"{variable} AS {dialect.Column(variable[1..])}");
            }
            else if (text.Length != 0 || parameter.Default is null)
            {
                arguments.Add($"{variable} = {value}");
            }
        }

        return $"{before}EXEC {name} {string.Join(SqlList.Comma, arguments)}".TrimEnd() + $";{(returned.Count == 0 ? null : $"\nSELECT {string.Join(SqlList.Comma, returned)};")}";
    }

    /// <summary>Writes a value. A number stays a number when the source does not know the type.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="text">Value as text.</param>
    /// <param name="type">Type, or an empty text.</param>
    /// <returns>The literal.</returns>
    private static string Literal(ISqlDialect dialect, string text, string type) => type.Length == 0 && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
        ? dialect.Literal(number)
        : dialect.Literal(text, type.Length == 0 ? null : type);
}
