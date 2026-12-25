// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Sources;

/// <summary>Translates the connection settings of other programs into those of the .NET providers.</summary>
internal static partial class ForeignSettings
{
    /// <summary>Setting that only this application knows.</summary>
    internal const string ReadOnly = "Read Only";

    /// <summary>Encryption setting of PostgreSQL and MySQL.</summary>
    private const string Encryption = "SSL Mode";

    /// <summary>Limit for the time to connect.</summary>
    private const string ConnectLimit = "Connection Timeout";

    /// <summary>Settings that a text for the PostgreSQL library has at least.</summary>
    private const int PairCount = 2;

    /// <summary>Reads settings that are separated by spaces, such as <c>host=db dbname=shop user=ann</c>.</summary>
    /// <param name="text">Copied text.</param>
    /// <returns>The settings, or null when the text is written in another way.</returns>
    internal static DbConnectionStringBuilder? ReadSpaced(string text)
    {
        var pairs = text.Contains(';', StringComparison.Ordinal) ? null : Spaced().Matches(text);
        if (pairs is not { Count: >= PairCount } || pairs[0].Index != 0)
        {
            return null;
        }

        var values = new DbConnectionStringBuilder();
        for (var index = 0; index < pairs.Count; index++)
        {
            var groups = pairs[index].Groups;
            var quoted = groups["quoted"];
            var value = quoted.Success ? quoted.Value.Replace(@"\'", "'", StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal) : groups["plain"].Value;
            values[groups["name"].Value] = value;
        }

        return values;
    }

    /// <summary>Keeps the settings that a provider accepts, under the names that it uses.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="values">Settings.</param>
    /// <param name="unused">Receives the names of the other settings.</param>
    /// <returns>A connection string of the provider.</returns>
    internal static string Translate(ProviderDialect dialect, DbConnectionStringBuilder values, ICollection<string> unused)
    {
        var provider = CreateBuilder(dialect);
        var accepted = new DbConnectionStringBuilder();
        foreach (string name in values.Keys)
        {
            var (key, value) = Translate(dialect, name, values[name].ToString() ?? string.Empty);
            try
            {
                if (key != ReadOnly)
                {
                    provider[key] = value;
                }

                accepted[key] = value;
            }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException or FormatException or OverflowException or InvalidCastException)
            {
                // Other programs have settings of their own, without which the server can be reached all the same.
                unused.Add(name);
            }
        }

        return accepted.ConnectionString;
    }

    /// <summary>Creates the settings of a provider.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <returns>Settings that refuse unknown names and values.</returns>
    private static DbConnectionStringBuilder CreateBuilder(ProviderDialect dialect)
    {
        if (dialect == ProviderDialect.PostgreSql)
        {
            return new NpgsqlConnectionStringBuilder();
        }

        return dialect == ProviderDialect.MySql ? new MySqlConnectionStringBuilder() : new SqlConnectionStringBuilder();
    }

    /// <summary>Translates one setting.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="name">Name in the copied text.</param>
    /// <param name="value">Its value.</param>
    /// <returns>Name and value for the provider. A name without a translation stays as it is.</returns>
    private static (string Name, string Value) Translate(ProviderDialect dialect, string name, string value)
    {
        var isPostgreSql = dialect == ProviderDialect.PostgreSql;
        return Plain(name) switch
        {
            "readonly" => (ReadOnly, value),
            "dbname" or "databasename" => ("Database", value),
            "user" or "username" => ("User ID", value),
            "hostaddr" => ("Host", value),
            "sslmode" when dialect != ProviderDialect.SqlServer => (Encryption, Mode(value, isPostgreSql)),
            "ssl" or "usessl" when dialect != ProviderDialect.SqlServer => (Encryption, Mode(IsTrue(value) ? "required" : "disabled", isPostgreSql)),
            "sslrootcert" => ("Root Certificate", value),
            "connecttimeout" when dialect == ProviderDialect.MySql => (ConnectLimit, value),
            "connecttimeout" when isPostgreSql => ("Timeout", value),
            "applicationname" => ("Application Name", value),
            "channelbinding" => ("Channel Binding", value),
            "targetsessionattrs" => ("Target Session Attributes", value),
            "minpoolsize" => (isPostgreSql ? "Minimum Pool Size" : "Min Pool Size", value),
            "maxpoolsize" => (isPostgreSql ? "Maximum Pool Size" : "Max Pool Size", value),
            _ => (name, value),
        };
    }

    /// <summary>Translates a kind of encryption.</summary>
    /// <param name="value">Word of another program.</param>
    /// <param name="isPostgreSql">Whether the provider for PostgreSQL gets the word.</param>
    /// <returns>Word of the provider.</returns>
    private static string Mode(string value, bool isPostgreSql) => Plain(value) switch
    {
        "verifyidentity" => "VerifyFull",
        "disable" or "disabled" or "none" => isPostgreSql ? "Disable" : "None",
        "prefer" or "preferred" => isPostgreSql ? "Prefer" : "Preferred",
        "require" or "required" => isPostgreSql ? "Require" : "Required",
        var other => other,
    };

    /// <summary>Reads a logical value.</summary>
    /// <param name="value">Text.</param>
    /// <returns>Whether it means yes.</returns>
    private static bool IsTrue(string value) => value is "1" || value.Equals(bool.TrueString, StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes what programs write differently in the same word.</summary>
    /// <param name="text">Word.</param>
    /// <returns>Lowercase letters without separators.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Plain(string text) =>
        text.Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();

    /// <summary>Finds settings that are separated by spaces.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\G\s*(?<name>[a-z_]+)\s*=\s*(?:'(?<quoted>(?:[^'\\]|\\.)*)'|(?<plain>[^\s']*))(?=\s|\z)", RegexOptions.CultureInvariant)]
    private static partial Regex Spaced();
}
