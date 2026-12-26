# Tables and rows

Open a table to look at its rows, find the ones you need, and change them without writing SQL. Nothing is stored until you select **Save**, and you can take back every step before that.

The examples use the sample database. Select **Try sample data** on the start page to open it.

## Look at the rows of a table

1. Double-click a table or view in the explorer. With the keyboard, select it and press <kbd>Enter</kbd>.
2. Scroll with the wheel, the bars or the arrow keys. Large tables are read in parts while you scroll.

Try it with `customers`. The page shows its rows, and the line below them says **400 rows**. For some large tables the total is not known at once. The line then says **About 1,000,000 rows** or **More than 200 rows**, and the exact number appears when you reach the end.

| To do this | Press |
| --- | --- |
| Go to the first or last row | <kbd>Ctrl</kbd>+<kbd>Home</kbd> or <kbd>Ctrl</kbd>+<kbd>End</kbd> |
| Go to the first or last column | <kbd>Home</kbd> or <kbd>End</kbd> |
| Go to a row by its number | <kbd>Ctrl</kbd>+<kbd>G</kbd>, enter the number, <kbd>Enter</kbd> |
| Find a text in the rows that are loaded | <kbd>Ctrl</kbd>+<kbd>F</kbd>, then **Next** (<kbd>F3</kbd>) or **Previous** (<kbd>Shift</kbd>+<kbd>F3</kbd>) |
| Open the menu of the current cell | <kbd>Shift</kbd>+<kbd>F10</kbd> |

An empty cell and a missing value are different things. A missing value appears as **null** in gray.

To stop reading a slow table, press <kbd>Esc</kbd> or select **Cancel** below the rows. The rows that arrived stay visible.

If the cells are too small or too large for you, select the gear at the top right and change **Text size of results**.

## Sort the rows

- Select a column name. The smallest value comes first, and an arrow appears beside the name.
- Select it again for the largest value first, and a third time to remove the order.
- Hold <kbd>Shift</kbd> and select a second column name to sort rows with the same first value by it. Numbers beside the arrows show which column counts first.

With the keyboard, go to a cell of the column, press <kbd>Shift</kbd>+<kbd>F10</kbd> and choose **Column**. The menu contains **Sort ascending**, **Sort descending**, **Add to the order** and **Remove from the order**. A right-click on the column name opens the same menu. In **Search commands** the same actions are called **Sort by this column, ascending** and **Sort by this column, descending**.

Tables with up to 100,000 rows start in the order of their primary key. Larger tables start in the order in which the source returns them.

## Show only some rows

### Use a value that you see

1. Go to a cell with the value, for example **Oslo** in the column `city`.
2. Right-click it, or press <kbd>Shift</kbd>+<kbd>F10</kbd>.
3. Select **Filter by this value** to see only these rows, or **Exclude this value** to hide them.

The condition **city is Oslo** appears above the rows, and the line below them shows how many were found.

### Enter a condition

1. Select **Add filter**, or press <kbd>Ctrl</kbd>+<kbd>L</kbd>. The column of the current cell is already chosen, and you can enter a value for it at once. You can also right-click the name of a column, and select **Filter this column…**.
2. To use another column, choose it in the first box, such as `joined`. You can type a part of its name.
3. Choose the comparison in the second box, such as **is on or after**. With the keyboard, open the list with <kbd>F4</kbd>, use the arrow keys, and press <kbd>Enter</kbd>.
4. Enter the value, such as `2024-01-01`, and select **Apply** or press <kbd>Enter</kbd>.

Further conditions narrow the rows: a row must meet all of them.

![Customers who joined since 2024, and a second condition that is being entered](images/table-filter.png)

The comparisons depend on the type of the column. For a yes or no column you choose **true** or **false**, and for bytes only whether there is a value.

| Comparison | Meaning |
| --- | --- |
| **is**, **is not** | The value is the same or another one. In ReactiveDB, SQLite and PostgreSQL, upper and lower case letters are different. In MySQL, MariaDB and SQL Server they usually count as the same. |
| **is one of** | One value of a list. Enter one value on each line and press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>, or tick the values when the column has a fixed list. |
| **contains**, **starts with**, **ends with** | A part of a text. Upper and lower case letters count as the same. |
| **is less than**, **is at most**, **is greater than**, **is at least** | Numbers. |
| **is before**, **is on or before**, **is after**, **is on or after** | Dates and times. Press <kbd>F4</kbd> to choose a day in the calendar. |
| **is between** | Both limits belong to the range. |
| **is empty**, **is not empty** | The value is missing, or it is a text without characters. |

### Change or remove a condition

- Select a condition above the rows to change it.
- Select the cross beside it, or press <kbd>Delete</kbd> while it has the keyboard, to remove it.
- **Clear all**, which appears beside two or more conditions, removes them all.
- **Show all rows** in the **…** menu also removes the search and the order.

### Search every column

1. Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>F</kbd>, or select the box **Find in all columns**.
2. Type a part of the value. The rows follow while you type.
3. Press <kbd>Esc</kbd> to empty the box.

This search reads the whole table, with numbers and dates as you see them. It does not search bytes. **Find…** (<kbd>Ctrl</kbd>+<kbd>F</kbd>) is different: it hides nothing and moves through the rows that are loaded already.

## Choose and arrange columns

1. Select **Columns…**.
2. Type a part of a name to shorten a long list.
3. Clear the check box of each column that you do not need, or press <kbd>Space</kbd>.
4. Select **Apply**.

| Button | What it does |
| --- | --- |
| **Show listed**, **Hide listed** | Shows or hides every column in the shortened list. |
| **First** (<kbd>Alt</kbd>+<kbd>Home</kbd>) and the arrows (<kbd>Alt</kbd>+<kbd>Up</kbd>, <kbd>Alt</kbd>+<kbd>Down</kbd>) | Moves the selected column. |
| **Freeze** | Keeps the columns up to the selected one at the left while you scroll sideways. Select it again to let them scroll. |
| **Reset** | Shows every column in the order of the table. |

You can also right-click a column name, or choose **Column** in the menu of a cell: **Hide column**, **Show all columns**, **Freeze up to this column**, **Unfreeze columns**, **Fit to contents** and **Copy name**. Drag the edge of a column name to change the width of the column.

The columns, conditions and order of a table are remembered until you close the application. Hidden columns stay in the database, and the form shows them too.

## See one row as a form

The form shows every column of one row below each other. It helps with wide tables and long texts.

1. Go to the row.
2. Select **Form**, or press <kbd>Alt</kbd>+<kbd>Enter</kbd>.
3. Press <kbd>Ctrl</kbd>+<kbd>Up</kbd> or <kbd>Ctrl</kbd>+<kbd>Down</kbd>, or use the arrows at the top, to see another row.
4. Press <kbd>Alt</kbd>+<kbd>Enter</kbd> again, or select the cross, to close it.

The form follows the current cell of the table. You can change the values in it, as described in [Change values](#change-values). When a table has many columns, **Find a column** shortens the list.

![The form with the values of the second order and its related rows](images/table-form.png)

## Follow related rows

When tables are connected by foreign keys, you can go from one row to the rows that belong to it.

1. Open `orders` and go to an order.
2. Right-click it, or press <kbd>Shift</kbd>+<kbd>F10</kbd>.
3. Choose **Go to referenced row** and then the customer or the store. Or choose **Rows that refer to this row** to see its lines in `order_lines`.

The other table opens with a condition for these rows. It replaces the conditions that this table had. Remove the condition to see all rows again. The form offers the same links under **Related rows**.

## Change values

You can change rows when the table has a primary key and its source can be changed. If not, the reason is below the rows. See [Which tables can be changed](#which-tables-can-be-changed).

1. Go to a cell and start to type. To keep the present text and change a part of it, double-click the cell or press <kbd>Enter</kbd> or <kbd>F2</kbd> instead.
2. Press <kbd>Enter</kbd> to go to the row below, or <kbd>Tab</kbd> to go to the next column. In a changed row, <kbd>Tab</kbd> also passes cells that you leave as they are. <kbd>Esc</kbd> keeps the earlier value.
3. Repeat this for other values. Changed cells are marked, and the buttons for the changes appear below the rows.
4. Select **Save 2 changes**, or press <kbd>Ctrl</kbd>+<kbd>S</kbd>.

The message **Saved 2 changes of customers.** tells that everything is stored. All changes are stored together or not at all.

Every type has its own input:

| Column | How to enter a value |
| --- | --- |
| Yes or no | Press <kbd>Space</kbd>, or choose **true** or **false**. |
| Date, time | Type it as `2026-01-31` or `2026-01-31 14:30:00`, or press <kbd>F4</kbd> for the calendar. |
| Number | Type it with the decimal separator of your system, such as `12.5`. |
| A fixed list of values | Press <kbd>F4</kbd> or type the first letters. |
| A row of another table | Press <kbd>F4</kbd> to [choose the row](#choose-a-row-of-another-table). |
| Long text, JSON, bytes | Press <kbd>Shift</kbd>+<kbd>F2</kbd> for a [larger window](#open-a-long-text-json-or-a-file). |

- **Set to null** (<kbd>Ctrl</kbd>+<kbd>0</kbd>, or <kbd>Delete</kbd>) removes the selected values. An empty text is another value: delete the characters and press <kbd>Enter</kbd> to store one.
- **Set to default** lets the database fill the selected cells when you save.

Both are in the menu of the cell.

### Choose a row of another table

1. Go to a cell that refers to another table, such as `customer_id` in `orders`.
2. Press <kbd>F4</kbd>. With the mouse, double-click the cell and select the magnifier in it.
3. Type a part of the name, such as `Silva`. All columns of the other table are searched.
4. Select the row and then **Choose**. With the keyboard, go to the row with the arrow keys and press <kbd>Enter</kbd>.

### Open a long text, JSON or a file

1. Go to the cell and press <kbd>Shift</kbd>+<kbd>F2</kbd>, or choose **Open value…** in its menu.
2. Change the text, or use one of the buttons:
   - **Load from file…** replaces the value with the content of a file. Use it to store a picture or document in a column with bytes.
   - **Save to file…** writes the value to a file.
   - **Indent** writes a JSON document on several lines.
3. Select **Use this value**.

Bytes are shown as hexadecimal digits, and pictures as pictures. The first 100,000 characters of a very long text are shown and cannot be changed there. Save such a text to a file, change the file and load it again. A file can have up to 256 MB, and text files must be in UTF-8 or another Unicode encoding.

In a table that you cannot change, the same window shows the value and saves it to a file.

## Add, copy and delete rows

- **Add a row:** Select **Add row**, or press <kbd>Insert</kbd> or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>N</kbd>. The new row is at the end. Cells with **DEFAULT** are filled by the database if you leave them as they are. <kbd>Tab</kbd> after the last value starts the next row.
- **Copy a row:** Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd>, or choose **Duplicate row** in the **…** menu. If the database does not number the rows itself, give the copy a new key before you save.
- **Delete rows:** Select the rows by their numbers at the left, and select **Delete** or press <kbd>Delete</kbd>. <kbd>Ctrl</kbd>+<kbd>Delete</kbd> deletes the rows of the selected cells. The rows are crossed out and are deleted when you save. After that, nothing is selected until you go to another row. The same happens when you undo a new row or delete it before you save.

All of this waits for **Save**, like changed values. A row that other tables still use cannot be deleted. The message then names the table, such as **Rows in 'orders' still use this row.** Delete or change those rows first.

![A changed city, a deleted row and a new row before they are saved](images/table-edit.png)

## Fill in many values

### Paste from a spreadsheet

1. Copy the cells in the spreadsheet.
2. Go to the first cell that should receive a value.
3. Press <kbd>Ctrl</kbd>+<kbd>V</kbd>, or choose **Paste cells** in the menu.

Cells beyond the last row become new rows. The message below tells how many rows were pasted, and values that do not fit are marked in red.

### Fill cells with the value above

1. Select the cell with the value, and extend the selection down with <kbd>Shift</kbd>+<kbd>Down</kbd> or the mouse.
2. Press <kbd>Ctrl</kbd>+<kbd>D</kbd>, or choose **Fill down** in the menu.

## Check, save or discard your changes

The buttons below the rows appear with the first change:

| Button | What it does |
| --- | --- |
| **Save 3 changes** (<kbd>Ctrl</kbd>+<kbd>S</kbd>) | Stores every change. |
| **Discard** | Drops every change, after a question. |
| **Preview SQL** | Shows the statements that store the changes. **Open in an editor** opens them in a query tab. Nothing is stored by that. |
| **Undo** (<kbd>Ctrl</kbd>+<kbd>Z</kbd>), **Redo** (<kbd>Ctrl</kbd>+<kbd>Y</kbd>) | Takes the last edit back, or repeats it. |

To return only some rows to their stored values, select them and choose **Discard changes of these rows** in the menu.

A change of many rows, such as a long paste, first has to read these rows. Until it ends, a message asks you to wait with other changes. You can press <kbd>Ctrl</kbd>+<kbd>S</kbd> at once: everything is saved as soon as the rows were read. To give this change up, press <kbd>Ctrl</kbd>+<kbd>Z</kbd> in the table.

If a value cannot be stored, it is marked in red. Go to it, or rest the pointer on it, to read what to correct, such as **'name' needs a value.** The button **1 row to correct** goes to the first such value.

If you close a page with changes, you are asked whether to save them. To stop a save that takes too long, for example because somebody else is changing the same row, select **Cancel** at the lower right. Nothing is stored then, and your changes stay on the page.

### When somebody else changed the same row

When you save, the window **This row was changed meanwhile** shows the **Original** value, **Yours** and the **Current** one.

1. Select **Save my values over the current ones** or **Keep the current values and drop my change**.
2. If several rows are affected, go through them with the arrows, or select **Use this choice for every row**.
3. Select **Continue saving**. **Cancel** stores nothing and keeps your changes on the page.

If somebody deleted the row, you choose between **Add the row again with my values** and **Leave the row deleted and drop my change**. If you delete a row that somebody changed, the choices are **Delete the row anyway** and **Keep the row**.

## Take back saved changes

This works in ReactiveDB databases, for changes that you saved on a table page and for rows that you imported into an existing table.

- Open the **…** menu or the **Database** menu and select the entry that names your last change, such as **Undo: Change 1 row of orders**. The earlier values return at once. In **Search commands**, look for **undo**.
- Select **Undo history…** to see the changes of the last 30 minutes. **Undo** takes one of them back, and **Repeat** does it again.

If a row was changed again after that, a window shows its **Saved**, **Earlier** and present (**Now**) values. Choose whether to restore the earlier values anyway or to leave these rows as they are.

In other sources, change the values back by hand. Use **Preview SQL** before you save when you need a record of what you change.

## See changes made elsewhere

Press <kbd>F5</kbd> or select **Refresh** to read the rows again. Your conditions and unsaved changes stay.

The row that you selected stays selected, also when it has another place now or when the table has another column. What you are typing in it stays too. If somebody deleted the row or removed the selected column, nothing is selected, and a message says so. A change that you made to a deleted row is kept, and you are asked about it when you save. In a very long table, a row can also move so far that it is not found again. Then nothing is selected either, and you find the row with a condition.

Several selected rows stay selected when they are still together. If another row came between them or one of them was deleted, only the current row stays selected, and a message says so.

In a ReactiveDB database, the notice **The database changed since these rows were read.** appears below the rows when something else stored data. Select **Refresh** to see it. Tick **Refresh automatically** to always see the present rows. **Stop refreshing rows automatically** in the **…** menu ends that. While you have unsaved changes or more than 400 selected rows, the rows are not refreshed automatically.

The notice also appears after changes to other tables of the same database.

## Add up and copy cells

Select several cells with <kbd>Shift</kbd> and the arrow keys or with the mouse. The line below the rows shows their number, and the sum, average, minimum and maximum of numbers.

In the menu of the selection:

- **Copy** (<kbd>Ctrl</kbd>+<kbd>C</kbd>) copies cells that you can paste into a spreadsheet.
- **Copy with column names** (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>C</kbd>) adds the names as the first line.
- **Copy as** offers **INSERT statements**, **JSON** and a **Markdown table**.

## Use the rows elsewhere

- **Show SQL of these rows** in the **…** menu opens the query with your conditions, order and columns in an editor. Continue there as described in [Queries and results](queries.md).
- **Export rows…** in the same menu writes exactly the rows that you filtered, with the visible columns, to a file. Changes that are not saved are not part of it. See [Move data](moving-data.md#export-rows).

## Which tables can be changed

| Source | Look, sort, filter | Change rows | Undo saved changes, notice about changes |
| --- | --- | --- | --- |
| ReactiveDB database | Yes | Yes | Yes |
| SQLite, PostgreSQL, MySQL, MariaDB, SQL Server | Yes | Yes | No. Press <kbd>F5</kbd> to see changes. |
| CSV, JSON, Parquet and other data files | Yes | No. Import the file first. | No |

In every source, these cannot be changed: views, tables without a primary key, databases that were opened for reading only, and columns that the source computes.

## All keys of a table page

| Key | Action |
| --- | --- |
| <kbd>F5</kbd> | Refresh rows |
| <kbd>Ctrl</kbd>+<kbd>L</kbd> | Add filter |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>F</kbd> | Find in all columns |
| <kbd>Ctrl</kbd>+<kbd>F</kbd>, <kbd>Ctrl</kbd>+<kbd>G</kbd> | Find in the loaded rows, go to a row |
| <kbd>Alt</kbd>+<kbd>Enter</kbd> | Show or close the form |
| <kbd>Enter</kbd> or <kbd>F2</kbd> | Edit the value |
| <kbd>Shift</kbd>+<kbd>F2</kbd> | Open the value in a larger window |
| <kbd>F4</kbd> | Open the list, calendar or related table of the value |
| <kbd>Space</kbd> | Change a yes or no value |
| <kbd>Ctrl</kbd>+<kbd>0</kbd> | Set to null |
| <kbd>Delete</kbd> | Remove the selected values, or delete the selected rows |
| <kbd>Insert</kbd> or <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>N</kbd> | Add row |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>D</kbd> | Duplicate row |
| <kbd>Ctrl</kbd>+<kbd>Delete</kbd> | Delete rows |
| <kbd>Ctrl</kbd>+<kbd>D</kbd> | Fill down |
| <kbd>Ctrl</kbd>+<kbd>V</kbd> | Paste cells |
| <kbd>Ctrl</kbd>+<kbd>Z</kbd>, <kbd>Ctrl</kbd>+<kbd>Y</kbd> | Undo edit, redo edit |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Save changes |

## Limits

- Dates and times with a time zone in PostgreSQL are shown in UTC, and a time that you type is taken as UTC.
- Special values such as `infinity` in PostgreSQL are shown, but you cannot type them. Use a query to store them.
- Very large tables without an index on a column need time to sort or filter by it. You can cancel this and continue with the rows that you had.
- A column is as wide as the first rows need. Drag the edge of its name, or choose **Fit to contents**, when a value ends with **…**.
