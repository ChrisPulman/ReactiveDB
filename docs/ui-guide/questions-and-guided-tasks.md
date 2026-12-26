# Questions and guided tasks

Get answers from your data, and change or clean many rows at once, without writing SQL. You choose tables, columns and totals, and the application writes the SQL. It is always there to read, and you can continue with it in an editor.

The examples use the sample database. To open it, select **New** > **Sample data**.

## Answer a question about your data

This example finds the total sales for each month and city. The sales are in three tables of the sample database, and the application knows how they belong together.

1. Select **sample shop 1** in the explorer, and press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Q</kbd>. You can also right-click the database and select **Ask a question**.
2. Under **What is your question about?**, select **order_lines**. Choose the table that has one row for each thing that you want to count or add up.
3. Under **Tables**, select **+ orders**, and then **+ stores**.
4. Under **Show**, select **Columns…**. Check **month of orders.placed** and **stores.city**, and select **Add**.
5. Select **Total…**. In **Of**, choose **Two values calculated together**. The fields below now contain **order_lines.quantity**, **multiplied by** and **order_lines.price**.
6. In **Name in the answer**, enter `Total sales`. Select **Add**.

The answer appears on the right while you choose. It starts with January 2024 and Amsterdam. The sentence above the rows tells what you asked: **Total sales (sum of quantity × price) for each month of placed and city of order_lines with orders and stores.** Read it to check that the question is the one that you mean.

![The total sales for each month and city, calculated from three tables](images/ask-a-question.png)

With the keyboard only:

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Q</kbd>, type `order_l`, and press <kbd>Enter</kbd>. The **Columns…** button now has the focus.
2. Press <kbd>Shift</kbd>+<kbd>Tab</kbd> until **+ orders** has the focus, and press <kbd>Enter</kbd>. Press <kbd>Tab</kbd> until **+ stores** has the focus, and press <kbd>Enter</kbd>.
3. Press <kbd>Tab</kbd> to go to **Columns…** or **Total…**, and <kbd>Enter</kbd> to open it. In a list of columns, the arrow keys move and <kbd>Space</kbd> checks a column. In a list of choices, the arrow keys choose, and <kbd>Alt</kbd>+<kbd>Down</kbd> shows all of them.
4. Press <kbd>Tab</kbd> until **Add** has the focus, and press <kbd>Enter</kbd>. In a text field, <kbd>Enter</kbd> adds at once. <kbd>Esc</kbd> closes the dialog without a change.

In a small window, the choices and the answer take turns. Select **Question** or **Answer** above them, or press <kbd>F5</kbd> to see the answer.

The answer shows the first 100 rows. To read all of them, [continue in an editor](#continue-with-the-sql). Tables with more than 2,000,000 rows are not read after every choice. Press <kbd>F5</kbd> when the question is complete.

## Add tables to a question

The buttons that start with **+** are tables that belong to the ones you have already chosen. The gray text beside the name shows which columns must be equal. The suggestions come from the foreign keys of the database. When there are none, they come from the names of the columns.

To add any other table:

1. Select **Other table…**.
2. Choose the **Table**.
3. Check the columns whose values must be equal in **Rows belong together when this column** and **is equal to this column of the new table**. They are filled in when a foreign key or the names of the columns connect the tables. Otherwise, choose them yourself.
4. Select **Add**.

A row without a partner in the other table is left out. To keep it, check **Also show rows without …** below the added table. The missing values are then empty.

Select the cross beside a table to remove it together with everything that uses its columns. The cross beside the first table starts again with another table.

When the text **… can be wrong** appears in red, an added table repeats the rows whose numbers you add up, and the total becomes too large. The text tells which table to remove, or which column to use.

## Choose what the answer shows

An answer without any choice shows every column. Add only what you need:

| Button under **Show** | What it adds |
| --- | --- |
| **Columns…** | One or more columns. A date is also offered as its year, month and day. |
| **Total…** | A number for each group of rows. The other columns that you show form the groups. |
| **Calculation…** | A value that is calculated for each row, such as a quantity multiplied by a price. |

The fields for totals and calculations:

| Field | What it does |
| --- | --- |
| **Show** | **Each value**, **Number of rows**, **Sum**, **Average**, **Smallest value**, **Largest value** or **Number of different values**. |
| **Of** | **A column**, **Two values calculated together** or **A formula in SQL**. |
| **Column**, **Calculation**, **Second value** | The parts of the calculation. Choose **A number** as the second value to enter it below, for example to multiply by 1.2. |
| **Period** | For dates: groups such as **Each quarter**, **Each week** or **Each hour of the day**. To group by one of them, choose **Each value** in **Show**. |
| **Formula** | For people who know SQL: any expression, such as `lower(city)`. |
| **Name in the answer** | The heading of the column. |

- To change a column, select its name. To remove it, select its cross.
- To move it to the left, select the arrow beside it.
- To leave out repeated rows, check **Show equal rows only once**.

## Show only some rows

1. Under **Only rows where**, select **Condition…**.
2. Choose the column in **Value**. You can also choose a total, for example to show only the cities with sales above an amount.
3. Choose the **Comparison**, and enter or choose what to compare with.
4. Select **Add**.

| Comparison | Use it for |
| --- | --- |
| **is**, **is not** | One value. Texts of the column are offered in a list. |
| **is less than**, **is at most**, **is greater than**, **is at least** | Numbers and dates |
| **is between** | A range. Both ends belong to it. |
| **contains**, **starts with**, **ends with** | Parts of a text |
| **is one of** | Several values, which you mark in a list. A value that no row has now stays in the condition. |
| **is empty**, **is not empty** | Missing values |

A row must meet every condition. Select a condition to change it, or its cross to remove it.

## Sort the answer and limit its rows

Groups are sorted by their first column until you choose another order.

1. Under **Order and number of rows**, select **Sorting…**.
2. Choose the column in **Sort by**, and **Largest, latest or Z first** or **Smallest, earliest or A first** in **Order**.
3. Select **Add**.

To see only the top of the list, choose a number in the list beside **Sorting…**. For example, sort by **Total sales** and choose **First 10 rows** to find the ten best results.

Press <kbd>Ctrl</kbd>+<kbd>Z</kbd> to undo any step of a question, and <kbd>Ctrl</kbd>+<kbd>Y</kbd> to do it again.

## Save a question and open it again

1. Select **Save question**, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>.
2. Enter a **Name**, and select **Save**.

A saved question keeps the choices and not the rows. It shows the current data each time.

To open it, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>G</kbd> and type a part of its name. You can also right-click a source and select **Queries** > **Open saved question…**. A question works with every source that has the same tables and columns.

To delete it, select the cross beside it in the same list. With the keyboard, press <kbd>Tab</kbd> to go to the entry, and then <kbd>Delete</kbd>. The next entry is selected afterwards, so that you can delete several questions one after another.

## Save an answer as a view

A view is a question that is stored in the database. Everybody who uses the database can open it like a table.

1. Select **Save as view**.
2. Enter the **Name of the view**, and select **Create view**.

The view appears in the explorer. **Save as view** is missing when you cannot create one, for example for data files and read-only databases.

## Continue with the SQL

- Select **Show SQL** to see the SQL of the answer below the rows. Select it again to hide the SQL.
- Select **Open in editor** to change the SQL or to read every row. The question stays open. See [Run a script](queries.md#run-a-script).

The rows of an answer have the same views as the result of a query. **Grid** shows the rows, and **Map** shows [the places on a map](#see-places-on-a-map). To draw a diagram, see [Charts and dashboards](charts-and-dashboards.md#draw-a-chart-of-a-result).

## See places on a map

The **Map** view appears above every result with a latitude and a longitude, or with a column of points, lines or areas. This also works for your own queries.

1. Right-click **stores** in the explorer, and select **Ask a question**.
2. Select **Map** above the rows.

Point at a shape to see its values. Select it to keep them below the map.

| Action | Mouse | Keyboard |
| --- | --- | --- |
| Move | Drag the map | Arrow keys |
| Zoom | Turn the wheel, or select **+** and **-** | <kbd>+</kbd>, <kbd>-</kbd> |
| Show everything | Select **Show everything** | <kbd>Home</kbd> |
| Next or previous shape | Select a shape | <kbd>Page Down</kbd>, <kbd>Page Up</kbd> |
| Forget the selected shape | | <kbd>Esc</kbd> |

When a result has several columns with positions, choose one in **Columns with the positions**.

The map shows a grid of degrees and no streets, because it works without the internet. It draws at most 50,000 shapes. A larger result shows an even selection of its rows, and the text above the map says so.

![The eight stores on the map, with the values of the selected one](images/places-on-a-map.png)

## Find a value anywhere

Use this when you know a name or a number, but not the table that contains it.

1. Right-click the source, and select **Queries** > **Find a value anywhere**.
2. Enter `Oslo` in **Text or number**, and select **Find** or press <kbd>Enter</kbd>.

**Oslo was found in 2 of 6 tables.** appears above the list of these tables. Under each name are the columns with the value, and beside it the number of rows. The rows of the first table are shown. Select another table to see its rows, and **Open in editor** to continue with them.

The search reads every column of every table, so it takes longer in a large database. You can select a table while the search still runs. Press <kbd>Esc</kbd> or select **Cancel** to stop it. To look for something else, enter it and press <kbd>Enter</kbd>. The running search then stops, and the new one starts.

## Choose a guided task

A guided task answers a common question or does a common job. You only choose the table and the columns.

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>G</kbd>, or right-click a source or a table and select **Guided tasks**.
2. Enter some words in **What do you want to do?**, for example `average` or `duplicates`.
3. Select the task, or press <kbd>Enter</kbd> for the first one. The arrow keys choose another one.
4. Choose the columns on the left. The most suitable table and columns are chosen already, and the answer appears at once.

If you start from a table, the task begins with this table.

**Show SQL**, **Open in editor** and **Save as view** work as they do for a question. Press <kbd>F5</kbd> to read the data again, and <kbd>Esc</kbd> to stop a long query.

![The list of guided tasks with the search box above it](images/guided-tasks.png)

The next sections describe every task under the title that you see in the list.

## Summarize rows

**Turn values into columns** compares groups side by side. The task starts with **orders** and shows a row for each month and a column for each status. Choose the headings in **One column for each value of** and **Values that become columns**, the rows in **One row for each**, and the number in **Show**.

**Turn columns into rows** does the opposite. Use it for a table with a column for each month or for each measurement. The columns in **Columns that stay** are repeated for each new row. Dates, texts and keys are chosen there already.

**Subtotals and grand total** adds rows with the text **All**. Choose the groups in **Groups, from large to small**, and move them with the arrows below the list. **Subtotals** offers three kinds: **For each group from left to right**, **For every combination of groups** and **For each column alone**.

**Distribution of values** divides the numbers of a column into equal ranges, and counts the rows in each range. Enter how many you want in **Number of ranges**.

**Typical values and spread** shows the smallest value, the lower quarter, the middle, the upper quarter, the largest value and the average. Choose a column in **For each** to compare groups, for example the temperature of each store.

**Relation between two numbers** tells whether two numbers rise and fall together. A **Correlation** near 1 or -1 is strong, and near 0 there is none. **Change per unit** and **Value at zero** describe the line through the points. **Explained share** tells how much of the change the line explains.

**Random sample** picks some rows of a large table. In ReactiveDB databases and data files, the same **Number of the sample** returns the same rows again. Leave it empty for other rows each time.

## Compare rows with each other

These tasks keep every row and add columns. Choose the numbers in **Numbers in** or **Rank by**, and the order in **In the order of**. Choose a column in **Start again for each** to calculate each group on its own. To try them, choose the table **sales_by_month** and the numbers in **revenue**.

| Task | What it adds |
| --- | --- |
| **Running total** | The sum of this row and all rows before it |
| **Moving average** | The average of the last rows. Enter how many in **Rows in each average**. |
| **Compare with the previous row** | The previous value, and the change as a number and in percent |
| **Rank rows** | The place of each row. **Equal values** decides whether rows with the same value share a place, and which place follows them. |

**Best rows of each group** keeps only the first rows of each group. For example, choose the table **products** to see the three most expensive products of each category.

## Summarize dates and times

**Totals with every date** shows each day, week, month, quarter or year, also those without any row. Use it before you draw a chart, because a missing month would otherwise be left out.

**Totals for short time slots** combines measurements into slots of some minutes or hours. Choose the **Length of a slot**. For example, choose **readings**, **6 hours**, **Average** and **temperature**.

**Join by the nearest time** adds the latest earlier row of another table, such as the price that was valid at the time of a sale. Choose the other table in **Table with the earlier values** and its columns in **Columns to add**. To compare only rows that belong together, choose the same column of both tables in **Only when this column** and **is equal to this column of the other table**, for example the store.

## Work with texts and documents

**Search texts** finds rows by words. The best matches come first, and the words stand in square brackets.

1. Enter `honey` in **Words to find**.
2. Choose **products** in **Table**, and select the columns in **Search in**.
3. The first search in a table of a ReactiveDB database needs an index. Select **Create the search index**. It stays current when rows change.

To search for several words, enter them with a space between them. **Find rows with** decides whether a row needs **all words** or **any of the words**.

![The search for green or honey in the products, with the best match first](images/search-texts.png)

The index covers the columns that were selected when you created it. You can search in some or in all of them. When you select another column, the task offers **Replace the search index**. The new index does not ignore any words. To keep such options, change the index with [Word search index…](design.md#search-a-text-for-words) instead.

Data files, read-only databases, tables without a key of one column and the other databases are searched without an index.

**Take a pattern out of texts** gets the first email address, number, web address, date or word with capital letters out of a longer text. Choose **My own pattern** in **Take out** to enter a regular expression.

**Split texts into rows** makes a row for each part of a list such as `red, green, blue`. Enter the sign between the parts in **Separated by**.

**Combine rows into one text** does the opposite. For example, choose **products**, **title** in **Combine** and **category** in **One text for each**.

**Read values from JSON documents** turns the values within documents into columns. Choose the column in **Documents in**, and check the values. When the documents contain a list, choose it in **One row for each** to get a row for each of its elements.

## Work with places and similar rows

**Nearby places** lists the rows within some kilometers of a place, the nearest first. The place is **a row of the table** or **coordinates**. For example, choose **stores**, **Amsterdam** and `1000` in **Within kilometers**. Select **Map** to see the places.

**Points in areas** finds the area that contains each point. The areas are a column of shapes in **Table with the areas**. **Show** offers **each point with its area**, **number of points in each area** and **points outside every area**.

**Positions along a route** works with lines. It finds **the point at a share of the route**, **a part of the route**, or **where a place lies on the route**.

**Similar rows** compares vectors, such as the embeddings of texts or pictures. Choose the row to compare with, and compare by **direction (cosine)** or **distance**.

The sample database has no areas, lines and vectors. A task without a suitable table tells what is missing.

## Find gaps, levels and duplicates

**Missing numbers and ranges** finds gaps in numbers that should have none, such as invoices. Choose **unbroken ranges** in **Show** to see the first and last number of each part without gaps.

**Hierarchy** puts rows below each other, such as employees below their manager. Choose the key of a row in **Each row has the key**, and the column with the key of the row above in **and the key of its superior row in**.

**Find duplicates** lists the values that appear in more than one row, and how often. For example, choose **customers** and check only **name**.

## Change many rows safely

The tasks under **Changes** all work in the same way:

1. Choose the table, the column and what to do. The rows on the right show the values before and after. Nothing has changed yet.
2. Check the number in the button above the rows, for example **Change 15 rows…**, and select the button.
3. Confirm the change.

All rows change together or not at all. If one row cannot be changed, the reason appears, and the table stays as it was. You can stop a long change with **Cancel** at the bottom of the window.

In a ReactiveDB table with a primary key, select **Undo** beside the button to take the change back. Undo is available until you close the page or make another change on it. When some of the rows were changed again since then, nothing is undone. In the other databases, and in tables without a key, a change cannot be undone. The question before the change says so.

Try it in the sample database: raise the price of all food by ten percent.

1. Open the task **Change many values**.
2. Choose **products** in **Table**, **price** in **Change** and **multiply by** in **How**. Enter `1.1` in **Value**.
3. Choose **category** in **Only rows whose**, **is** in **Comparison** and **Food** in **Value**.
4. Select **Change 15 rows…**, and then **Change 15 rows**. **15 rows changed** appears at the bottom of the window.
5. Select **Undo**. **15 rows restored** appears.

![Prices of all food before and after they are raised by ten percent](images/change-many-values.png)

### Change many values

**How** offers what suits the column: **set to a value**, **multiply by**, **add**, **remove spaces at both ends**, **capital letters**, **small letters** and **remove the value**. Without a column in **Only rows whose**, every row changes.

### Fill empty values

Shows how many values are missing in each column, and fills them with **the most frequent value**, **the average** or **a value that I enter**. Check **Texts with nothing or only spaces are empty too** to fill texts that contain only spaces.

### Find and replace

Replaces a text in one column. Capital and small letters are different, and spaces before and after the text count. Check **Only where it is the whole value** to leave longer texts as they are.

### Remove duplicates

Keeps one of the rows that are equal, and deletes the others. At first, every column except the key must be equal. Uncheck the columns that may differ. **Keep the row by** and **with the** decide which row stays. The table needs a key.

### Delete or archive old rows

Deletes the rows whose date is older than some years, months or days. Check **Copy the rows into another table first** to keep them in another table of the same database. The table is created when it does not exist.

Rows that other tables refer to cannot be deleted. Delete the rows of the other tables first.

### Number the rows of a table

Adds a column with a number for each row, and makes it the key of the table. New rows get the next number. Only tables without a key are offered. Use this task when a table cannot be edited because it has no key.

## Which source supports what

| | ReactiveDB | Data files | SQLite | PostgreSQL | MySQL and MariaDB | SQL Server |
| --- | --- | --- | --- | --- | --- | --- |
| Questions, saved questions, map, find a value | Yes | Yes | Yes | Yes | Yes | Yes |
| **Save as view** | Yes | No | Yes | Yes | Yes | Yes |
| **Join by the nearest time** | Yes | Yes | No | Yes | No | Yes |
| **Take a pattern out of texts** | Yes | Yes | No | Yes | Yes | No |
| **Points in areas**, **Positions along a route**, **Similar rows** | Yes | Yes | No | No | No | No |
| **Changes** | Yes | No | Yes | Yes | Yes | Yes |
| **Number the rows of a table** | Yes | No | No | Yes | Yes | Yes |
| **Undo** of a change | Tables with a key | | No | No | No | No |
| Other tasks | Yes | Yes | Yes | Yes | Yes | Yes |

The list shows only the tasks that the selected source supports. A read-only source offers no changes.

## Keys

| Keys | Action |
| --- | --- |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>Q</kbd> | Ask a question |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>G</kbd> | Show the guided tasks |
| <kbd>F5</kbd> | Read the answer again |
| <kbd>Esc</kbd> | Stop a query |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Save the question |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd>, <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Undo a step of the question, or do it again |

## Limits

- An answer shows its first 100 rows. **Open in editor** reads all of them.
- A question joins tables where one column equals one other column. Use an editor for other rules.
- **Turn values into columns** makes at most 200 columns.
- **Undo** takes longer than the change. 100,000 rows need some seconds, and a million rows can need several minutes. You can stop it with **Cancel**, and the rows then keep their new values.
- In ReactiveDB databases and data files, a column name with an apostrophe, or with the word `AS` between spaces, cannot be read. Rename such a column first.
