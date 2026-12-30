# Get started

This chapter shows the main parts of the application in about ten minutes. You look at sample data, get an answer without writing SQL, save it, and then make a database of your own.

## Start the application

From the source code, with the .NET 11 SDK installed, run this command in the repository folder:

```bash
dotnet run --project apps/ReactiveDB.UI -f net11.0
```

To get a program that starts without the SDK, see [Create a package](../ReactiveDBUI.md#run-it).

The start page asks what you would like to do. The buttons in the middle are the most common ways to begin, and the groups below them list more tasks.

![The start page with the first steps](images/start.png)

When the application starts for the first time, it registers itself for `.dbrx` files. Double-click a database to open it when ReactiveDB is the default handler. See [file associations](window-and-keyboard.md#open-dbrx-files-with-a-double-click) for how to change the default or turn off registration.

## Update the application

Stable desktop releases check for updates when you start the application and once a day while it stays open. To turn this off, clear **Check for updates automatically** in Settings. You can still choose **Check for updates** from the menu or command palette to see the result. Prereleases and runs from the SDK do not self-update.

When a newer release is available for your computer, an **Update** icon appears in the top bar. Select it to see the version, download progress and release notes. The download starts automatically.

- Choose **Install** when the download is ready to close and restart. Answer any questions about unsaved edits or transactions. Cancelling the close keeps your session open.
- Choose **Later** to keep working. After a verified download, closing the application normally installs the update without reopening it. If you have several instances open, replacement waits for the last one to close.

On Windows, an application from the installer updates itself in the same way. It waits while Windows installs or removes another program. If that takes longer than five minutes, the update is offered again after the next start. [Install on Windows](../ReactiveDBUI.md#install-on-windows) explains installing and removing it.

If the location is read-only, use **Download page** to get the [latest release](https://github.com/ChrisPulman/ReactiveDB/releases/latest). Extract it to a dedicated folder where you can also create files beside the installation. The updater never asks for administrator rights.

On macOS, place the app on a writable volume that supports atomic exchange, such as APFS. Keep personal files outside the app. After the first successful update, check the saved `ReactiveDB.app.saved-…` folder beside the app for personal files before deleting it.

If an update is interrupted, open the application again from the same path. Leave the update folder beside it in place. The updater checks the files before opening a window and restores the previous release if the first launch failed. If another program has locked an application file, close that program and try again.

Choose **Check for updates** to see why a check or installation failed. Background checks stay quiet. If the certificate revocation service is unavailable, the update waits until verification succeeds. Check your connection and try again later, or wait for the next daily check.

## Look at sample data

1. On the start page, select **Try sample data**.

   **sample shop 1** appears in the list on the left, which is called the explorer. It is a small shop with customers, orders and products. It exists only in memory, so you can change and delete everything without risk.

2. Double-click **orders**.

A page opens with the rows of the table. Scroll as far as you like: rows are read when you reach them. Select a column header to sort by it, or type in **Find in all columns** to search.

![The table orders opened from the explorer](images/table.png)

The words above the rows show other sides of the same table. **Structure** lists its columns and keys, **Profile** describes its values, and **Relations** shows how it belongs to other tables. See [Tables and rows](tables.md).

## Ask a question

How many orders did each store have?

1. Select **orders** in the explorer, and press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Q</kbd>. You can also right-click the table and select **Ask a question**.
2. Under **Tables**, select **+ stores**. The application knows how the two tables belong together.
3. Under **Show**, select **Total…**. **Number of rows** is already chosen. Select **Add**.
4. Select **Columns…**, check **stores.name**, and select **Add**.

The answer is at the right, and the sentence above it says what it shows. It changes with every step.

![The number of orders of each store](images/question.png)

To see the SQL that the application wrote, select **Show SQL**. [Questions and guided tasks](questions-and-guided-tasks.md) explains totals, conditions, maps and tasks such as finding duplicates.

## See it as a chart and save it

1. Select **Chart** above the answer.
2. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>E</kbd>.
3. Choose **Excel workbook (.xlsx)** as the format, check the place under **Save to**, and select **Export**.

When the file is ready, **Open folder** shows it in the file manager.

![The same answer as a chart](images/question-chart.png)

The **…** button above a chart saves it as a picture. See [Charts and dashboards](charts-and-dashboards.md) and [Move data](moving-data.md#export-rows).

## Make your own database

1. Select **New** > **New ReactiveDB database…**.
2. Enter a place and a name that ends with `.dbrx`, such as `shop.dbrx`, and select **Create**.

**shop.dbrx** appears in the explorer. Now add a table:

1. Select **shop.dbrx**, and press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>T</kbd>. The new table already has an `id` column that is numbered automatically.
2. Enter `products` as the table name.
3. Enter `name` as the name of the second column, and press <kbd>Enter</kbd> to add another one.
4. Name it `price`, and press <kbd>Tab</kbd>. The type becomes `DECIMAL(18,2)`, which suits amounts of money. The arrow in this field lists other types.
5. Select **Create table…**, read the steps, and select **Create table**.

![The new table products with three columns](images/first-table.png)

[Design tables and other objects](design.md) explains keys, references, checks and indexes.

## Enter rows

The new table is open.

1. Select **Add row**.
2. Type `Kettle`, press <kbd>Tab</kbd>, type `39.90`, and press <kbd>Tab</kbd> again to start the next row.
3. Type more rows in the same way.
4. Press <kbd>Ctrl</kbd>+<kbd>S</kbd>, or select the **Save** button below the rows. It also shows the number of changes.

Nothing is stored before you save. Until then, <kbd>Ctrl</kbd>+<kbd>Z</kbd> takes back one step at a time, and **Database** > **Undo: …** takes back a change that you have already saved.

If the rows are already in a file, do not type them. [Import the file](moving-data.md#import-a-file-into-a-new-table) instead.

## Close and return

Close the window at any time. Saved changes are safe, and the application asks about unsaved ones. The next time, your database is in the lower part of the **Open** menu and on the start page.

## Find anything

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> and type what you want to do, such as `backup` or `dark`. The list also finds tables and open pages, and shows the shortcut of each command.

## Next steps

| You want to… | Read |
| --- | --- |
| Open your own files, databases and servers | [Open and combine sources](opening-sources.md) |
| Write SQL | [Queries and results](queries.md) |
| Bring in, save and copy data | [Move data](moving-data.md) |
| Look after a database | [Look after a database](administration.md) |
| Look up something else | [Contents of this guide](README.md) |
