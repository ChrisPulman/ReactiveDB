// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Creates a small shop database in memory with places, sales and measurements over time.</summary>
internal static class SampleShop
{
    /// <summary>Tables, relations, rows and views.</summary>
    private const string Script = """
        CREATE TABLE stores (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, city VARCHAR NOT NULL, country VARCHAR NOT NULL,
            longitude DOUBLE, latitude DOUBLE, opened DATE);
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR NOT NULL, email VARCHAR UNIQUE, city VARCHAR, country VARCHAR,
            joined DATE, is_member BOOLEAN);
        CREATE TABLE products (id INTEGER PRIMARY KEY, title VARCHAR NOT NULL, category VARCHAR, price DECIMAL(10,2) NOT NULL, in_stock BOOLEAN);
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id), store_id INTEGER REFERENCES stores(id),
            placed TIMESTAMP NOT NULL, status VARCHAR);
        CREATE TABLE order_lines (order_id INTEGER REFERENCES orders(id), product_id INTEGER REFERENCES products(id),
            quantity INTEGER NOT NULL, price DECIMAL(10,2) NOT NULL, PRIMARY KEY (order_id, product_id));
        CREATE TABLE readings (store_id INTEGER REFERENCES stores(id), at TIMESTAMP NOT NULL, temperature DOUBLE, visitors INTEGER);
        INSERT INTO stores VALUES
            (1, 'Harbour Street', 'Lisbon', 'Portugal', -9.1393, 38.7223, DATE '2014-03-01'),
            (2, 'Old Town', 'Prague', 'Czechia', 14.4378, 50.0755, DATE '2015-06-15'),
            (3, 'Canal House', 'Amsterdam', 'Netherlands', 4.9041, 52.3676, DATE '2016-09-01'),
            (4, 'Market Hall', 'Copenhagen', 'Denmark', 12.5683, 55.6761, DATE '2017-04-20'),
            (5, 'Garden Square', 'London', 'United Kingdom', -0.1276, 51.5072, DATE '2018-02-10'),
            (6, 'Riverside', 'Vienna', 'Austria', 16.3738, 48.2082, DATE '2019-05-05'),
            (7, 'Station Corner', 'Milan', 'Italy', 9.1900, 45.4642, DATE '2021-10-01'),
            (8, 'North Gate', 'Oslo', 'Norway', 10.7522, 59.9139, DATE '2023-03-12');
        INSERT INTO products
            SELECT CAST(i AS INTEGER) + 1 AS id,
                list_extract(['Green', 'Black', 'Herbal', 'White', 'Roasted'], CAST(i % 5 AS INTEGER) + 1) || ' '
                    || list_extract(['tea', 'coffee', 'mug', 'honey', 'biscuits', 'chocolate', 'teapot', 'filter'], CAST(floor(i / 5) AS INTEGER) + 1) AS title,
                list_extract(['Drinks', 'Drinks', 'Kitchen', 'Food', 'Food', 'Food', 'Kitchen', 'Kitchen'], CAST(floor(i / 5) AS INTEGER) + 1) AS category,
                CAST(2.5 + (i * 37 % 29) * 0.75 AS DECIMAL(10,2)) AS price,
                i % 7 <> 0 AS in_stock
            FROM generate_series(0, 39) t(i);
        INSERT INTO customers
            SELECT CAST(i AS INTEGER) AS id,
                list_extract(['Ana', 'Ben', 'Chloe', 'Daniel', 'Emma', 'Farid', 'Grace', 'Hiro', 'Ines', 'Jonas', 'Kemi', 'Lucas'], CAST(i % 12 AS INTEGER) + 1) || ' '
                    || list_extract(['Silva', 'Novak', 'Okafor', 'Tanaka', 'Dubois', 'Rossi', 'Khan'], CAST(i % 7 AS INTEGER) + 1) AS name,
                'customer' || i || '@example.com' AS email, s.city AS city, s.country AS country,
                DATE '2022-01-01' + CAST(i * 37 % 1200 AS INTEGER) AS joined, i % 3 <> 0 AS is_member
            FROM generate_series(1, 400) t(i) JOIN stores s ON s.id = CAST(i * 5 % 8 AS INTEGER) + 1;
        INSERT INTO orders
            SELECT CAST(i AS INTEGER) AS id, CAST(i * 7 % 400 AS INTEGER) + 1 AS customer_id,
                CAST((i * i % 11 + i) % 8 AS INTEGER) + 1 AS store_id, TIMESTAMP '2024-01-01 08:00:00' + INTERVAL (i * 261) MINUTE AS placed,
                CASE WHEN i > 3980 THEN 'open' WHEN i > 3900 THEN 'sent' WHEN i % 25 = 0 THEN 'returned' ELSE 'delivered' END AS status
            FROM generate_series(1, 4000) t(i);
        INSERT INTO order_lines
            SELECT CAST(floor(i / 2) AS INTEGER) + 1 AS order_id, p.id AS product_id, CAST((i * 3 + floor(i / 7)) % 4 AS INTEGER) + 1 AS quantity, p.price AS price
            FROM generate_series(0, 7999) t(i) JOIN products p ON p.id = CAST(i * 7 % 40 AS INTEGER) + 1;
        INSERT INTO readings
            SELECT CAST(i % 8 AS INTEGER) + 1 AS store_id, TIMESTAMP '2025-01-01 00:00:00' + INTERVAL (CAST(floor(i / 8) AS INTEGER)) HOUR AS at,
                round(18 + 4 * sin(i / 1500.0) + 2 * cos(i / 31.0), 1) AS temperature, CAST(30 + 25 * sin(i / 61.0) + i % 8 AS INTEGER) AS visitors
            FROM generate_series(0, 23999) t(i);
        CREATE VIEW sales_by_store AS
            SELECT s.name AS store, s.city AS city, count(*) AS order_lines, sum(l.quantity * l.price) AS revenue
            FROM order_lines l JOIN orders o ON o.id = l.order_id JOIN stores s ON s.id = o.store_id GROUP BY s.name, s.city;
        CREATE VIEW sales_by_month AS
            SELECT date_trunc('month', o.placed) AS month, count(DISTINCT o.id) AS orders, sum(l.quantity * l.price) AS revenue
            FROM order_lines l JOIN orders o ON o.id = l.order_id GROUP BY date_trunc('month', o.placed);
        """;

    /// <summary>Creates the database.</summary>
    /// <param name="number">Number shown when several in-memory databases are open.</param>
    /// <param name="cancellationToken">Stops the creation.</param>
    /// <returns>The session.</returns>
    internal static async Task<IDataSession> CreateAsync(int number, CancellationToken cancellationToken)
    {
        var session = new NativeSession(NativeStore.CreateMemory(null), $"sample shop {number}", "In memory, discarded when closed");
        try
        {
            _ = await session.ExecuteAsync(Script, cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
