// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks connection strings built from the connection form.</summary>
public sealed class ProviderTextTests
{
    /// <summary>PostgreSQL settings with their own names.</summary>
    private const string PostgreSqlSettings = "Host,Port,Database,Username,Application Name,Include Error Detail,Timeout,Command Timeout,SSL Mode";

    /// <summary>MySQL settings with their own names.</summary>
    private const string MySqlSettings = "Server,Port,Database,User ID,Application Name,Allow User Variables,Connection Timeout,Default Command Timeout,SSL Mode";

    /// <summary>SQL Server settings with their own names.</summary>
    private const string SqlServerSettings = "Data Source,Initial Catalog,User ID,Application Name,Connect Timeout,Command Timeout,Encrypt,Trust Server Certificate";

    /// <summary>Changed time limit for a connection.</summary>
    private const int ConnectSeconds = 7;

    /// <summary>Changed time limit for a statement.</summary>
    private const int CommandSeconds = 60;

    /// <summary>Form values without options. The password holds characters that end a setting.</summary>
    private static readonly ServerDetails Server = new("db.example", 1234, "sales", "reader", $"{Guid.NewGuid():N};y='z'", string.Empty);

    /// <summary>Every server sees the name of the application, waits a limited time for a connection and never ends a statement by itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SetsDefaults()
    {
        await Assert.That(Read(ProviderDialect.PostgreSql, Server, PostgreSqlSettings)).IsEqualTo("db.example|1234|sales|reader|ReactiveDB|True|15|0|Prefer");
        await Assert.That(Read(ProviderDialect.MySql, Server, MySqlSettings)).IsEqualTo("db.example|1234|sales|reader|ReactiveDB|True|15|0|Preferred");
        await Assert.That(Read(ProviderDialect.SqlServer, Server, SqlServerSettings)).StartsWith("db.example,1234|sales|reader|ReactiveDB|15|0|");
        foreach (var dialect in ProviderDialect.Servers)
        {
            await Assert.That(Read(dialect, Server, "Password")).IsEqualTo(Server.Password);
        }
    }

    /// <summary>Additional settings replace the defaults, and the fields of the form replace both.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesPrecedence()
    {
        var server = Server with { Extra = "Timeout=3;Host=other;Search Path=a;SSL Mode=Require" };
        await Assert.That(Read(ProviderDialect.PostgreSql, server, $"{PostgreSqlSettings},Search Path")).IsEqualTo("db.example|1234|sales|reader|ReactiveDB|True|3|0|Require|a");
        server = server with { ConnectSeconds = ConnectSeconds, CommandSeconds = CommandSeconds, Encryption = ServerEncryption.Verified };
        await Assert.That(Read(ProviderDialect.PostgreSql, server, PostgreSqlSettings)).IsEqualTo("db.example|1234|sales|reader|ReactiveDB|True|7|60|VerifyFull");
        server = Server with { Extra = "UseAffectedRows=true;AllowUserVariables=false", ConnectSeconds = ConnectSeconds, CommandSeconds = CommandSeconds };
        await Assert.That(Read(ProviderDialect.MySql, server, $"{MySqlSettings},Use Affected Rows")).IsEqualTo("db.example|1234|sales|reader|ReactiveDB|True|7|60|Preferred|False");
    }

    /// <summary>A wrong additional setting is named in every message, in place of the words of the provider.</summary>
    /// <param name="extra">Additional settings.</param>
    /// <param name="expected">Part of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Keepalives=30", "The additional setting 'keepalives' is not known, or its value is not possible.")]
    [Arguments("Port=many", "The additional setting 'port' is not known, or its value is not possible.")]
    [Arguments("fast", "separated by semicolons")]
    public async Task NamesWrongSettings(string extra, string expected)
    {
        foreach (var dialect in ProviderDialect.Servers)
        {
            await Assert.That(() => Read(dialect, Server with { Extra = extra }, "Password")).Throws<ArgumentException>().WithMessageContaining(expected);
        }
    }

    /// <summary>The choices for encryption reach every provider.</summary>
    /// <param name="encryption">Name of the choice.</param>
    /// <param name="expected">PostgreSQL mode, MySQL mode, SQL Server encryption and trust.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(ServerEncryption.None), "Disable None False|False")]
    [Arguments(nameof(ServerEncryption.Required), "Require Required True|True")]
    [Arguments(nameof(ServerEncryption.Verified), "VerifyFull VerifyFull True|False")]
    public async Task ChoosesEncryption(string encryption, string expected)
    {
        var server = Server with { Encryption = Enum.Parse<ServerEncryption>(encryption) };
        string[] modes =
        [
            Read(ProviderDialect.PostgreSql, server, PostgreSqlSettings).Split('|')[^1],
            Read(ProviderDialect.MySql, server, MySqlSettings).Split('|')[^1],
            Read(ProviderDialect.SqlServer, server, "Encrypt,Trust Server Certificate"),
        ];
        await Assert.That(string.Join(' ', modes)).IsEqualTo(expected);
    }

    /// <summary>A certificate authority is used where the provider has one, and refused in plain words where it has none.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChoosesAuthority()
    {
        var server = Server with { Authority = "/certificates/root.pem" };
        await Assert.That(Read(ProviderDialect.PostgreSql, server, "Root Certificate")).IsEqualTo(server.Authority);
        await Assert.That(ProviderText.MySql(server)).Contains(server.Authority);
        await Assert.That(() => ProviderText.SqlServer(server)).Throws<ArgumentException>();
    }

    /// <summary>Reads settings of a built connection string.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="server">Form values.</param>
    /// <param name="names">Comma-separated settings.</param>
    /// <returns>Values separated by vertical bars, empty for a setting that is not written.</returns>
    private static string Read(ProviderDialect dialect, ServerDetails server, string names)
    {
        var text = new DbConnectionStringBuilder { ConnectionString = dialect.Build(server) };
        return string.Join('|', Array.ConvertAll(names.Split(','), name => text.TryGetValue(name, out var value) ? value : string.Empty));
    }
}
