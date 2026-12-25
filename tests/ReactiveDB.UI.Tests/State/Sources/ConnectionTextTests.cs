// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State.Sources;

/// <summary>Tests connection strings that users paste and copy. Passwords are created for each run.</summary>
public sealed class ConnectionTextTests
{
    /// <summary>Server in the examples.</summary>
    private const string Host = "db";

    /// <summary>Database in the examples.</summary>
    private const string Database = "shop";

    /// <summary>User in the examples.</summary>
    private const string User = "ann";

    /// <summary>Certificate authority in the examples.</summary>
    private const string Authority = "/ca.pem";

    /// <summary>Seconds in the examples.</summary>
    private const int Seconds = 7;

    /// <summary>Address of SQL Server.</summary>
    private const string SqlServerAddress = "tcp:db,1444";

    /// <summary>Password of this run, with characters that end a setting.</summary>
    private static readonly string Password = $"it's;{Guid.NewGuid():N}=";

    /// <summary>Connection strings of .NET programs are recognized with all settings, which a copy, a recent server and a saved connection keep without the password.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsConnectionStrings()
    {
        const int postgreSqlPort = 5433;
        const int mySqlPort = 3307;
        var postgreSql = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = postgreSqlPort,
            Database = Database,
            Username = User,
            Password = Password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = Authority,
            Timeout = Seconds,
            CommandTimeout = Seconds,
            KeepAlive = Seconds,
        };
        await CheckAsync(postgreSql.ConnectionString, "PostgreSQL|db|5433|shop|ann|Verified|/ca.pem|7|7", "7");
        var mySql = new MySqlConnectionStringBuilder
        {
            Server = Host,
            Port = mySqlPort,
            Database = Database,
            UserID = User,
            Password = Password,
            SslMode = MySqlSslMode.Required,
            ConnectionTimeout = Seconds,
            DefaultCommandTimeout = Seconds,
            Keepalive = Seconds,
        };
        await CheckAsync(mySql.ConnectionString, "MySQL|db|3307|shop|ann|Required||7|7", "7");
        var sqlServer = new SqlConnectionStringBuilder
        {
            DataSource = SqlServerAddress,
            InitialCatalog = Database,
            UserID = User,
            Password = Password,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            ConnectTimeout = Seconds,
            CommandTimeout = Seconds,
            MultipleActiveResultSets = true,
        };
        await CheckAsync(sqlServer.ConnectionString, "SQL Server|db|1444|shop|ann|Verified||7|7", "True");
    }

    /// <summary>Addresses of other programs are recognized.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsAddresses()
    {
        var password = Uri.EscapeDataString(Password);
        await CheckAsync($"postgresql://ann:{password}@db/shop?sslmode=verify-full", "PostgreSQL|db|5432|shop|ann|Verified|||", string.Empty);
        await CheckAsync($"jdbc:postgresql://db:6000/shop?user=ann&password={password}", "PostgreSQL|db|6000|shop|ann|Automatic|||", string.Empty);
        await CheckAsync($"mariadb://ann:{password}@db/shop", "MySQL|db|3306|shop|ann|Automatic|||", string.Empty);
        await CheckAsync($"sqlserver://ann:{password}@db:1433;databaseName=shop", "SQL Server|db|1433|shop|ann|Automatic|||", string.Empty);
    }

    /// <summary>Other text is rejected with an example of what is expected.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("hello")]
    [Arguments("https://example.org/shop")]
    [Arguments("Database=shop;Unknown Setting=1")]
    public async Task ExplainsOtherText(string text)
    {
        var error = await Assert.That(() => ConnectionText.Parse(text, null, [])).Throws<InputException>();
        await Assert.That(error!.Message).Contains("postgresql://ann@server/shop");
    }

    /// <summary>The words of other programs are translated, and settings that no provider has are named.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="expected">Expected settings.</param>
    /// <param name="unused">Expected names of settings that are not used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("postgresql://ann@db/shop?sslmode=require&channel_binding=require", "PostgreSQL|db|5432|shop|ann|Required|||", "")]
    [Arguments("postgres://ann@db:6543/shop?pgbouncer=true&connection_limit=1", "PostgreSQL|db|6543|shop|ann|Automatic|||", "pgbouncer,connection_limit")]
    [Arguments("postgresql+psycopg2://ann@db/shop", "PostgreSQL|db|5432|shop|ann|Automatic|||", "")]
    [Arguments("DATABASE_URL=\"postgres://ann@db/shop\"", "PostgreSQL|db|5432|shop|ann|Automatic|||", "")]
    [Arguments("host=db port=5433 dbname='my shop' user=ann connect_timeout=7", "PostgreSQL|db|5433|my shop|ann|Automatic||7|", "")]
    [Arguments("Server=db;Port=5432;Database=shop;Min Pool Size=1", "PostgreSQL|db|5432|shop||Automatic|||", "")]
    [Arguments("jdbc:mysql://db/shop?user=ann&useSSL=false&serverTimezone=UTC", "MySQL|db|3306|shop|ann|None|||", "serverTimezone")]
    [Arguments("mysql://ann@db/shop?ssl-mode=VERIFY_IDENTITY", "MySQL|db|3306|shop|ann|Verified|||", "")]
    [Arguments("jdbc:sqlserver://db;databaseName=shop;user=ann;encrypt=true", "SQL Server|db|1433|shop|ann|Verified|||", "")]
    [Arguments("Host=db;Unknown Setting=1", "PostgreSQL|db|5432|||Automatic|||", "unknown setting")]
    [Arguments("Data Source=C:\\data\\shop.db", "SQLite|C:\\data\\shop.db|0|||Automatic|||", "")]
    [Arguments("jdbc:sqlite:/data/shop.sqlite", "SQLite|/data/shop.sqlite|0|||Automatic|||", "")]
    [Arguments("sqlite:////data/my%20shop.db", "SQLite|/data/my shop.db|0|||Automatic|||", "")]
    public async Task TranslatesOtherPrograms(string text, string expected, string unused)
    {
        var names = new List<string>();
        await Assert.That(Describe(ConnectionText.Parse(text, null, names))).IsEqualTo(expected);
        await Assert.That(string.Join(',', names)).IsEqualTo(unused);
    }

    /// <summary>An instance of SQL Server is found by its name. A port would select another one.</summary>
    /// <param name="server">Server in a connection string.</param>
    /// <param name="expected">Server for the provider and in the copy.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(@".\SQLEXPRESS", @".\SQLEXPRESS")]
    [Arguments(@"(localdb)\MSSQLLocalDB", @"(localdb)\MSSQLLocalDB")]
    [Arguments(@"db\sales,1500", @"db\sales,1500")]
    [Arguments("db", "db,1433")]
    public async Task NamesInstancesOfSqlServer(string server, string expected)
    {
        var address = ConnectionText.Parse($"Data Source={server};Initial Catalog=shop", null, []);
        await Assert.That(new SqlConnectionStringBuilder(ProviderText.SqlServer(address.Details)).DataSource).IsEqualTo(expected);
        await Assert.That(new SqlConnectionStringBuilder(ConnectionText.Write(address)).DataSource).IsEqualTo(expected);
    }

    /// <summary>The address of SQL Server can contain the port, as other programs write it.</summary>
    /// <param name="server">Address.</param>
    /// <param name="host">Expected server.</param>
    /// <param name="port">Expected port.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("db", "db", 1433)]
    [Arguments("db,1500", "db", 1500)]
    [Arguments("tcp:db , 1500", "db", 1500)]
    [Arguments("db,", "db", 1433)]
    [Arguments(@"db\sales,1500", @"db\sales", 1500)]
    public async Task SeparatesThePort(string server, string host, int port) =>
        await Assert.That(ConnectionText.Locate(server, ProviderDialect.SqlServer.DefaultPort)).IsEqualTo((host, port));

    /// <summary>Reads a text and compares what each way to keep it restores.</summary>
    /// <param name="text">Connection string or address.</param>
    /// <param name="expected">Expected settings.</param>
    /// <param name="extra">Part of the settings that have no field.</param>
    /// <returns>Completion after the checks.</returns>
    private static async Task CheckAsync(string text, string expected, string extra)
    {
        var address = ConnectionText.Parse(text, null, []);
        await Assert.That(Describe(address)).IsEqualTo(expected);
        await Assert.That(address.Details.Password).IsEqualTo(Password);
        await Assert.That(address.Details.Extra).Contains(extra);
        await Assert.That(address.Details.Extra.Length == 0).IsEqualTo(extra.Length == 0);

        address = address with { Details = address.Details with { IsReadOnly = true } };
        var plain = address with { Details = address.Details with { Password = string.Empty } };
        var copy = ConnectionText.Write(address);
        await Assert.That(copy).DoesNotContain(Password);
        await Assert.That(ConnectionText.Parse(copy, null, [])).IsEqualTo(plain with { Details = plain.Details with { IsReadOnly = false } });
        var recent = address.ToRecent();
        await Assert.That($"{recent}").DoesNotContain(Password);
        await Assert.That(ServerAddress.From(recent)).IsEqualTo(plain);
        var saved = address.ToSaved("Work", false);
        await Assert.That($"{saved}").DoesNotContain(Password);
        await Assert.That(ServerAddress.From(saved, string.Empty)).IsEqualTo(plain with { Details = plain.Details with { Label = saved.Name } });
        await Assert.That(ServerAddress.From(saved, Password)).IsEqualTo(address with { Details = address.Details with { Label = saved.Name } });
        await Assert.That(saved.Adapter is Servers.PostgreSql or Servers.MySql).IsEqualTo(address.Dialect != ProviderDialect.SqlServer);
    }

    /// <summary>Lists the settings that have a field.</summary>
    /// <param name="address">Address.</param>
    /// <returns>Settings without the password.</returns>
    private static string Describe(ServerAddress address)
    {
        var details = address.Details;
        return $"{address.Dialect.Name}|{details.Host}|{details.Port}|{details.Database}|{details.User}|{details.Encryption}|{details.Authority}|{details.ConnectSeconds}|{details.CommandSeconds}";
    }
}
