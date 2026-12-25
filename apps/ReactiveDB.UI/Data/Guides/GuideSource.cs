// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A source for which questions and guided tasks write SQL.</summary>
/// <param name="Session">Open source.</param>
/// <param name="Flavor">Language of the source.</param>
internal sealed record GuideSource(IDataSession Session, SqlFlavor Flavor)
{
    /// <summary>Gets the SQL writer of the source.</summary>
    internal ISqlDialect Dialect => Session.Dialect;

    /// <summary>Gets the adapter of a relational source, or null for ReactiveDB and files.</summary>
    internal ProviderDialect? Provider => (Session as ProviderSession)?.Provider;

    /// <summary>Gets a value indicating whether rows and tables can be changed.</summary>
    internal bool CanWrite => Session switch
    {
        NativeSession native => !native.IsReadOnly,
        ProviderSession server => !server.IsReadOnly,
        _ => false,
    };

    /// <summary>Gets a value indicating whether a query can be stored as a view.</summary>
    internal bool CanSaveView => CanWrite && (Dialect.Features & DialectFeatures.Design) != 0;

    /// <summary>Recognizes a source.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>The source, or null when it cannot answer questions.</returns>
    internal static GuideSource? Of(IDataSession session) => session switch
    {
        NativeSession or FileSession => new(session, SqlFlavor.Native),
        ProviderSession { Catalog: not null } server => new(session, Find(server.Provider)),
        _ => null,
    };

    /// <summary>Finds how the values of a column are typed and compared.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The rules.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ColumnFormat Format(ColumnModel column) => ColumnFormats.For(Provider, column.Type);

    /// <summary>Finds the language of a relational source.</summary>
    /// <param name="provider">Adapter.</param>
    /// <returns>The language.</returns>
    private static SqlFlavor Find(ProviderDialect provider)
    {
        if (provider == ProviderDialect.Sqlite)
        {
            return SqlFlavor.Sqlite;
        }

        if (provider == ProviderDialect.PostgreSql)
        {
            return SqlFlavor.PostgreSql;
        }

        return provider == ProviderDialect.MySql ? SqlFlavor.MySql : SqlFlavor.SqlServer;
    }
}
