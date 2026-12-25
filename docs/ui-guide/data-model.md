# See and describe the data model

A data model is the plan of a database: its tables, their columns, and the relations between them. This chapter shows how to look at that plan as a diagram, write it to a file, use it in a C# program, and fill new tables with invented rows.

The examples use the sample database. Select **Try sample data** on the start page to create it. It appears in the explorer as **sample shop 1**.

Every command in this chapter can be found in three places:

- Right-click a source, schema or table in the explorer. With the keyboard, select the entry and press <kbd>Shift</kbd>+<kbd>F10</kbd>. Some commands are in the submenus **Analysis** and **Import and export**.
- Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> and type a part of the command name. The list has the commands for the entry that is selected in the explorer.
- In the diagram, right-click a table.

## Show a diagram of all tables

1. In the explorer, right-click the source, for example **sample shop 1**.
2. Select **Show diagram**.

A tab named **Diagram of sample shop 1** opens. Every box is a table. A line of text in a box is a column with its data type. A table with very many columns ends with a line such as **12 more columns**.

![The diagram of the sample shop, where the selected table orders and its related tables stand out](images/diagram.png)

| Sign | Meaning |
| --- | --- |
| Key before a column | Primary key: the value that identifies a row |
| Linked key before a column | Foreign key: the value names a row of another table |
| Line between two tables | A relation |
| End with three prongs | Many rows of this table can belong to one row of the other table |
| End with two short strokes | Exactly one row |
| End with a stroke and a circle | One row or none, because the column can be empty |

If a source has more than 60 tables, the diagram starts with the 60 tables that have the most relations. The text at the bottom then says, for example, **60 of 214 tables**. Select **Show all 214** beside it to add the others.

A schema of a server database has its own diagram. Right-click the schema and select **Show diagram**. **Show all** then adds the tables of the other schemas. For MySQL and MariaDB, right-click your database instead of the source, because the source has the tables of all databases on the server.

## Show the tables around one table

1. In the explorer, right-click a table, for example **orders**.
2. Select **Analysis** > **Show diagram of relations**.

The page of the table opens with its **Relations** section. It shows the table and every table that is directly related to it. You can also double-click a table and select **Relations** at the top of its page.

To see more, right-click a table in the diagram and select **Add related tables**.

## Move around in a diagram

| To do this | With the mouse | With the keyboard |
| --- | --- | --- |
| Select a table | Click it | Arrow keys go to the next table in that direction |
| Move the view | Drag the free space. <kbd>Shift</kbd>+wheel moves it to the side | <kbd>Ctrl</kbd>+arrow keys |
| Zoom | Turn the wheel, or select **−** and **+** at the bottom | <kbd>+</kbd> and <kbd>-</kbd> |
| Show the original size | Select the percentage at the bottom | <kbd>0</kbd> |
| Show the whole diagram | **Fit** | <kbd>Home</kbd> |
| Move a table | Drag its box | <kbd>Shift</kbd>+arrow keys |
| Open a table | Double-click it | <kbd>Enter</kbd> |
| Open the menu of a table | Right-click it | <kbd>Shift</kbd>+<kbd>F10</kbd> |
| Read the tables again | | <kbd>F5</kbd> |

When you select a table, its lines and the tables that are related to it stand out.

The menu of a table also has commands for the database, such as **Rename…** and **Delete table…**. The diagram stays open and reads the tables again.

**Keys only** hides all columns that do not belong to a key or relation. Use it for large diagrams.

**Arrange** places the tables automatically again and forgets the places that you gave them.

Right-click the free space for the same commands: **Choose tables…**, **Show all tables**, **Arrange**, **Fit**, **Save as SVG…** and **Save as PNG…**.

The application remembers the places of the tables, and the chosen tables, until you close it. They are not stored in the database.

## Find a table in a diagram

1. Press <kbd>Ctrl</kbd>+<kbd>F</kbd>, or select **Find a table**.
2. Type a part of the name.
3. Press <kbd>Enter</kbd> to go to the next match, and <kbd>Shift</kbd>+<kbd>Enter</kbd> to go back.

All matches get a colored frame. The text beside the input says how many tables match, and how many of them are not shown. <kbd>Enter</kbd> adds those tables to the diagram when it reaches them. <kbd>Esc</kbd> returns to the diagram.

## Choose the tables of a diagram

1. Select **Tables…** above the diagram.
2. Check the tables that you want to see. Views are in the list too, and start unchecked. Type in **Filter the list** to find an entry.
3. Select **Show**.

**All** and **None** check or clear the tables that the list shows at the moment, so you can combine them with the filter. **Add related** also checks the tables that are related to the checked ones.

To remove a single table, right-click it and select **Hide from this diagram**. This changes the diagram only. The table stays in the database.

## Create a relation

A relation makes sure that a value always names an existing row. In the sample database, **readings** refers to **stores** in this way.

1. In the diagram, drag from the column that will hold the reference to the key column of the other table. With the keyboard, select the table, press <kbd>Shift</kbd>+<kbd>F10</kbd>, select **New relation…**, choose the table under **Refers to**, and select **Next**. This list has only the tables of the diagram that have a key.
2. Check the columns in the dialog. The other table needs a primary key or a unique constraint.
3. If the source supports it, enter a **Name**, and choose what happens **When a referenced row is deleted** and **When a referenced key changes**.
4. Read the statement under **SQL that will run**. **Copy** and **Open in editor** below it let you keep it.
5. Select **Create relation**.

The new line appears in the diagram. If the table has values that do not exist in the other table, the source refuses the relation, and nothing changes.

This changes the database. To undo it, remove the foreign key as described in [Add keys, references, checks, and indexes](design.md#add-keys-references-checks-and-indexes).

The diagram of a SQLite file cannot create relations. [Add a reference](design.md#add-keys-references-checks-and-indexes) in the structure of the table instead. Sources that are open read-only do not offer it either.

## Save a diagram as an image

1. Select **Save image…** above the diagram.
2. Select **SVG image…** or **PNG image…**.
3. Choose a folder and a name, and save.

The image has all tables of the diagram, also those outside the window, in the colors of the present theme. Use SVG for documents and web pages, because it stays sharp at every size. Use PNG for programs that cannot read SVG. A very large diagram is made smaller to fit into a PNG image. The message at the bottom then says so.

## Write a script that creates the tables again

A script is a text file with SQL statements. Use it to create the same tables in another database, or to keep a readable copy.

1. In the explorer, right-click the source, a schema or a table.
2. Select **Import and export** > **Script as SQL…**.
3. Under **Write for**, choose the product that will run the script. The product of your source is the first one.
4. Set the options:

   | Option | Effect |
   | --- | --- |
   | **Remove existing tables first** | The script starts with DROP statements. When somebody runs it, the tables and their rows in that database are deleted first. Views and functions of the same name are replaced too. Rights that users have on these objects are not part of the script. |
   | **Add the rows** | The script also contains the rows. |
   | **Most rows of each table** | Limits the rows. Leave it empty to write all rows. A row that refers to a row outside the limit is left out, so that the script still runs. The message at the bottom says how many tables have more rows. |
   | **Result** | **Open in a new editor**, or **Save as a file**. For a file, select **Browse…** beside **File**, and choose a folder and a name. |

5. Select **Write script**.

![The window Script sample shop 1 with PostgreSQL selected and the rows added](images/script-dialog.png)

The statements are in an order that works: a table comes before the tables that refer to it. Writing a script never changes your database.

For another product, the application converts data types, keys, default values and simple conditions. What it cannot convert is listed in comments at the start of the script. Read them before you run it. Views are written as comments, and functions and triggers are only listed, because their SQL differs too much.

You can write scripts for ReactiveDB, PostgreSQL, MySQL or MariaDB, SQLite and SQL Server. A data file such as a CSV file becomes a table.

Use a file for many rows. If you type the name of a file that exists, it is replaced. An editor takes scripts up to a limited size, and the dialog tells you when a script is too long for it. Lists and other nested values are written as text for products that do not have them.

## Write a description of the tables

A description, also called a data dictionary, explains the tables to other people. It lists columns, data types, keys, relations, comments and row counts.

1. In the explorer, right-click the source, a schema or a table.
2. Select **Import and export** > **Describe tables…**.
3. Select **Browse…** beside **File**, and choose a folder and a name. A name that ends in `.html` becomes a web page. A name that ends in `.md` becomes a Markdown file. A file with the same name is replaced.
4. For a web page, leave **Add a diagram** checked to include an image of the tables.
5. Select **Write description**.

The message at the bottom names the file. A web page is a single file without connections to the internet, so you can send it by email. It has links between related tables, and it follows the light or dark setting of the browser.

Servers only know an estimate of their row counts. The description then says **about**. Row counts of views are not included, because counting them would run their query.

## See what uses a table, view or column

Do this before you change or remove something. It shows what would stop working.

1. In the explorer, right-click a table, view, column, sequence or function, for example the table **orders**.
2. Select **Analysis** > **What uses this?**.

The dialog lists the entries that need it and says why, for example a view that reads it or a table that refers to it. If the list is empty, nothing in this source uses the entry.

- **What uses this one?** (<kbd>Alt</kbd>+<kbd>Right</kbd>) continues with the selected entry.
- **Back** (<kbd>Alt</kbd>+<kbd>Left</kbd>) returns to the entry before.
- **Open** (<kbd>Enter</kbd>) closes the dialog and opens the selected entry.

The list knows only the database itself. It cannot see programs, saved queries or other databases.

SQL Server tells only the owners of a database which views, functions and default values use a table. For other users, the list has only the tables that refer to it.

## Fill a table with sample data

Use this to try a new table, a report or a program before there is real data. The rows are invented, but they fit the columns, the keys and the relations of the table.

1. In the explorer, right-click the table, for example **customers**.
2. Select **Fill with sample data…**.
3. Enter the **Number of rows**.
4. Check how each column is filled. The application suggests values from the column name, the data type and the conditions of the table.
5. Look at the preview of the first 20 rows. **Other values** shows another selection.
6. Select **Add rows**.

![The window Fill customers with sample data with a kind of value for each column and a preview of the rows](images/sample-data.png)

The new rows are added to the rows that already exist. While they are stored, you see the progress. Select **Cancel** to stop. Then none of the new rows stay.

| Under **Values** | You get | Under **Setting** |
| --- | --- | --- |
| **Set by the database** | The default value, or a number that the database counts | |
| **Following numbers** | One number after the other | The first number |
| **Number** | Numbers from a range | `1 to 100` |
| **Date** | Dates from a range | `2025-01-01 to 2025-12-31` |
| **Time of day**, **Yes or no**, **Words**, **Unique identifier** | Values of that kind | |
| **From a list** | One of your values | `new, paid, sent`. Put a value that contains a comma in quotation marks: `"small, red", large` |
| **Existing key** | A value that exists in the related table | |
| **First name**, **Last name**, **Full name**, **Email address**, **Company**, **Street**, **City**, **Country**, **Telephone number** | Invented personal data. Email addresses do not belong to anybody. | |
| **No value** | The column stays empty | |

**Empty %** is the share of rows that get no value in that column. It is offered only if the column can be empty.

Good to know:

- Fill the tables in the order of their relations. **orders** needs rows in **customers** first. If the related table is empty, the column stays empty, or the dialog says that you have to fill that table first.
- If each row of the related table can be used only once, you can add at most as many rows as are still unused.
- The application does not understand complicated conditions. The database then refuses the rows, nothing is stored, and the message names the condition.
- There is no undo after the rows are stored. Fill a copy of the database if you need the original.

## Copy a table or query as C# code

This is for people who write programs with .NET.

1. In the explorer, right-click a table or view, and select **Copy as C#**. For a query, right-click its tab above the editor and select **Copy as C#**.
2. Paste the text into a file of your project.

The text has a record with one property for each column, and a method that reads the rows into it. For a table, it also has a method that adds a row with parameters. For a ReactiveDB database, it also shows how to subscribe to changes with `ObserveQuery`. The code uses the ReactiveDB package. For servers and SQLite files, add the package of the database driver too.

Data types come from the definition of a table. For a query, they come from its first 1,000 rows, so check columns that can be empty.

## Which sources support what

| Command | ReactiveDB | SQLite | PostgreSQL, MySQL, MariaDB, SQL Server | Data files |
| --- | --- | --- | --- | --- |
| **Show diagram**, **Relations** | Yes | Yes | Yes | No |
| **New relation…** | Yes | No | Yes | No |
| **Script as SQL…**, **Describe tables…** | Yes | Yes | Yes | Yes |
| **What uses this?** | Yes | Yes | Yes | No |
| **Fill with sample data…** | Yes | Yes | Yes | No |
| **Copy as C#** | Yes | Yes | Yes | No |

A source that is open read-only does not offer **New relation…** and **Fill with sample data…**.

A diagram that you return to shows the changes that you made in the meantime. When another program changed the tables of a SQLite file or a server, press <kbd>F5</kbd>. When the tables cannot be read again, the diagram stays as it is, and the message at the bottom gives the reason.
