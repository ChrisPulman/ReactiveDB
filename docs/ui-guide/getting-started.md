# Get started

This chapter creates a small shop database, asks it a question and saves the answer. You need about ten minutes and no other data.

## Start the application

From the source code, with the .NET 11 SDK installed, run this command in the repository folder:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0
```

To get a program that you can start without the SDK, see [Create a package](../ReactiveDBUI.md#run-it).

![The window before anything is open](images/start.png)

When it starts, the application registers itself for `.dbrx` files, so that a double-click on a database opens it. [Turn this off](window-and-keyboard.md#open-dbrx-files-with-a-double-click) if you do not want it.

## Know the window

- The bar at the top has the menus **New**, **Open** and **Database**, and the buttons **Connect…** and **New query**. The theme buttons and **Settings** are on the right.
- The list on the left is the **explorer**. It shows every source that is open, with its tables and columns.
- The large area holds one tab for each query. A tab has an SQL editor above and the results below.
- The line at the bottom shows messages and the progress of long operations.

Drag the line between two areas to make one of them larger.

## Create a database

1. Select **New** > **ReactiveDB database…**.
2. Choose a folder, enter the name `shop` and save.

**shop.dbrx** appears in the explorer, and an editor opens beside it.

To try things without a file, select **New** > **In-memory database** instead. Its contents are lost when you close it.

## Create a table with some rows

1. Click in the editor, press <kbd>Ctrl</kbd>+<kbd>A</kbd>, and replace the text with this script:

   ```sql
   CREATE TABLE products (
       id INTEGER PRIMARY KEY,
       name VARCHAR NOT NULL,
       category VARCHAR,
       price DECIMAL(10, 2),
       stock INTEGER DEFAULT 0
   );

   INSERT INTO products VALUES
       (1, 'Espresso machine', 'Kitchen', 249.00, 12),
       (2, 'Kettle', 'Kitchen', 39.90, 40),
       (3, 'Desk lamp', 'Office', 24.50, 65),
       (4, 'Office chair', 'Office', 189.00, 8),
       (5, 'Notebook', 'Office', 3.20, 500),
       (6, 'Water bottle', 'Outdoor', 14.75, 120);
   ```

2. Press <kbd>F5</kbd> or select **Run**.

The line below the results says **6 rows changed**, and **products** appears in the explorer. The rows are already saved. There is no separate save command.

## Look at the table

Double-click **products** in the explorer. A new tab opens and shows its rows.

![The rows of the products table](images/table.png)

Select the arrow beside **products** to see its columns and their types.

## Ask a question

1. Press <kbd>Ctrl</kbd>+<kbd>N</kbd> to open another editor.
2. Click in the editor, press <kbd>Ctrl</kbd>+<kbd>A</kbd>, and enter this query. It adds up the value of the stock in each category:

   ```sql
   SELECT category, count(*) AS products, sum(price * stock) AS stock_value
   FROM products
   GROUP BY category
   ORDER BY stock_value DESC;
   ```

3. Press <kbd>F5</kbd>.

The results show one row for each category, with the most valuable stock first.

## Save the answer

1. Select **Export…**.
2. Choose the file type **Excel workbook** and save the file.

The message at the bottom names the file. You can also select cells and press <kbd>Ctrl</kbd>+<kbd>C</kbd> to paste them into a spreadsheet.

## Close and return

Close the window at any time. Finished changes are safe. The next time, select **Open** and choose **shop.dbrx** in the lower part of the menu.

## Next steps

- [Open other databases and data files](opening-sources.md)
- [Learn more about queries and results](queries.md)
- [Bring your own data into the database](moving-data.md#import-a-data-file)
