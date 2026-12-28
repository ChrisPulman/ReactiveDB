# Charts and dashboards

Turn a result into a chart, see at a glance what a table contains, find out why a query is slow, and keep important numbers in view on a live dashboard. The examples use the sample database. To open it, select **New** > **Sample data**.

## Draw a chart of a result

1. Select **sample shop 1** in the explorer, and select **New query**.
2. Replace the text in the editor with this query, and press <kbd>F5</kbd>:

   ```sql
   SELECT * FROM sales_by_month ORDER BY month
   ```

3. Select **Chart** above the result.

A line shows the orders of each month. The application chooses the first chart from the columns: dates become a line, names become columns or bars, and two columns of numbers become dots.

To see the revenue instead, clear **orders** and check **revenue** under **Values** beside the chart.

The other views of the same result are **Grid** for the rows, **Summary** for [the contents of each column](#summarize-the-columns-of-a-result), and **Plan** for [the way to the rows](#find-out-why-a-query-is-slow). The **Chart** and **Summary** views need a result with at least one row.

![The revenue of each month as a line, with the value of January 2025](images/chart-of-a-result.png)

## Change a chart

Use the fields beside the chart. In a small window, select **Chart options** above the chart to see them. The chart changes at once.

| Field | What it does |
| --- | --- |
| **Chart type** | The shape of the chart. See the next table. |
| **Horizontal axis** or **Groups** | The column with the dates, numbers or names. **Row number** draws the rows in their order, and **All rows together** makes one group. |
| **Values** or **Value** | The columns with the numbers. |
| **Calculation** | How the rows of one group become one number: **Number of rows**, **Sum**, **Average**, **Smallest** or **Largest**. **Every row** draws each row on its own. |
| **One series for each** | A column whose values get their own color, for example a line for each store. |
| **Vertical axis** | The second grouping of a heat map. |
| **Group dates by** | **Automatic**, **Second**, **Minute**, **Hour**, **Day**, **Week**, **Month**, **Quarter** or **Year**. |
| **Stack the series** | Puts the series on top of each other. |

| Chart type | Use it for |
| --- | --- |
| **Line**, **Area** | Changes over time |
| **Columns** | A few groups with short names |
| **Bars** | Many groups, or long names |
| **Scatter** | Two numbers that may depend on each other. Each dot is one row. |
| **Donut** | Shares of a whole with few parts |
| **Histogram** | How often small, medium and large values occur |
| **Heat map** | Two groupings at once. The stronger the color, the larger the number. |
| **Box plot** | The spread in each group: the box holds the middle half of the values, the line inside is the middle value, and the thin lines reach to the smallest and the largest value. |

To see a line for each store, run `SELECT * FROM readings`, select **Chart**, and choose **store_id** in **One series for each**.

The settings stay when the query runs again, and when another query returns columns with the same names. After you change the text of a query, the result starts with **Grid**. Select **Chart** again to continue.

## Read exact values from a chart

Point at the chart. A line marks the place, and a box shows the values there.

With the keyboard:

| Keys | Action |
| --- | --- |
| <kbd>Tab</kbd> | Go to the chart |
| <kbd>Left</kbd>, <kbd>Right</kbd> | Next value. In **Bars**, the next series. |
| <kbd>Up</kbd>, <kbd>Down</kbd> | Next series, or the next row of a heat map. In **Bars**, the next bar. |
| <kbd>Page Up</kbd>, <kbd>Page Down</kbd> | Several values at once |
| <kbd>Home</kbd>, <kbd>End</kbd> | First or last value |
| <kbd>+</kbd>, <kbd>-</kbd> | Zoom in or out |
| <kbd>Ctrl</kbd>+<kbd>Left</kbd>, <kbd>Ctrl</kbd>+<kbd>Right</kbd> | Move the visible part |
| <kbd>0</kbd> | Show everything |
| <kbd>Esc</kbd> | Remove the mark, then show everything |

A screen reader reads the selected value and a short description of the whole chart.

## Zoom into a chart

- Drag across the part that you want to see.
- Or hold <kbd>Ctrl</kbd> and turn the wheel.

A dense line shows more detail after you zoom in. Select **Show everything**, or double-click the chart, to go back. Bars, donuts and heat maps have no zoom.

## Include every row of a large result

A result shows the first 1,000 rows, and its chart uses the same rows. A note below the chart says so.

Select **Use all rows** above the chart. The query runs again and every row is counted, but the rows are not kept in memory. This works for millions of rows. The line below the chart shows the progress. Select **Cancel** or press <kbd>Esc</kbd> to stop. The earlier chart stays.

## Save or copy a chart

1. Select **More chart actions** (the three dots above the chart).
2. Select one of these:
   - **Copy as a picture** puts the chart on the clipboard. Paste it into a document or a message.
   - **Save as PNG…** creates a picture for documents and web pages.
   - **Save as SVG…** creates a drawing that stays sharp at every size.
   - **Add to dashboard…** keeps the chart [on a dashboard](#build-a-dashboard).

The picture has the size, the colors and the visible part of the chart on the screen.

## Summarize the columns of a result

Select **Summary** above a result. Every column has a line with the share of filled rows, the number of different values, the smallest and the largest value, and the average of numbers. The small bars show how the values are distributed.

Select a column for its details:

- **Middle value** and **Middle half**. Half of the rows are below the middle value. The middle half leaves out the smallest and the largest quarter.
- **Distribution** for numbers and dates.
- **Most frequent values** for text and other values. Select a value to open a query with its rows.

When the result has more rows than the grid shows, the first line says so. Select **Use all rows** to read all of them. Numbers with the word **About** are estimates.

In a small window, press <kbd>Enter</kbd> to open a column, and <kbd>Esc</kbd> or **All columns** to go back.

## Find out what a table contains

Use the profile to get to know a table, or to check data before you rely on it.

1. Double-click `customers` in the explorer.
2. Select **Profile**.

You see the same facts as in a summary, for the whole table. A large table starts with a first look at 10,000 rows. Tables with up to 1,000,000 rows then continue with all rows by themselves. For a larger one, select **Use all rows**. **Cancel** or <kbd>Esc</kbd> stops the work and keeps the first look. **Refresh** starts again, for example after a change of the table.

**Read every value** in the details reads one complete column, when its distribution comes from a part of the rows.

A line with a symbol below a column points out something:

| Text | Meaning |
| --- | --- |
| **Every value is different, so it can identify a row** | The column can be a key. |
| **Almost every value is different**, **3 repeated values in an almost unique column** | The column looks like a key but has duplicates. |
| **Always empty**, **Empty in 25% of the rows** | Values are missing. |
| **The same value in every row** | The column says nothing about a row. |
| **Values far from the others, such as 90000** | Possible typing errors. |
| **Text that contains only numbers**, **Text that contains only dates** | The column could have a better type. |

Select the column for its details. When the text is about some of the rows, such as empty or repeated values, **Show rows** beside it opens them.

![The profile of customers with a small chart for each column, and the most frequent values of city](images/table-profile.png)

The profile changes nothing in the table. It describes the first 200 columns.

## Find out why a query is slow

The plan describes in plain words how the source finds the rows.

1. Run this query:

   ```sql
   SELECT * FROM order_lines WHERE product_id = 7
   ```

2. Select **Plan** above the result.

To see the plan without running the query, place the cursor in it and press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>X</kbd>, or select **Tools** > **Explain the query**. The plan opens in its own tab.

The steps are listed below each other. The number of rows beside a step is the first thing to look at: a step that reads many rows to find a few is slow. A warning names such a step.

- **Run and measure** runs the query and adds the real numbers of rows and the time. The rows are not shown. **Cancel** or <kbd>Esc</kbd> stops it.
- **Show source text** shows the plan as the source wrote it, and **Show steps** goes back.
- **Explain again** (the round arrow) reads the plan again, for example after a change of the table.

Only a single query that reads data has a plan. A query with parameters is explained with their values. When it did not run yet, the application asks for them.

![The plan of a query that reads every row of order_lines, with the advice to create an index](images/query-plan.png)

### Create a suggested index

An index is a sorted list of values that lets the source go straight to the matching rows.

1. Select **Create index…** beside the warning.
2. Change **Index name** if you like, and check **SQL that will run**.
3. Select **Create index**.

The plan is read again. The warning is gone, and the step names the index. **Copy** and **Open in editor** let you run the statement later or somewhere else.

An index needs space and makes changes of the table a little slower. To remove it, run `DROP INDEX order_lines_product_id_idx`. MySQL and SQL Server also need `ON` and the name of the table.

If the source expects a very different number of rows than it finds, the plan offers **Update statistics…** instead. The source then counts its values again. No rows change.

### What each source tells you

| Source | Expected rows | Time and rows of each step after **Run and measure** |
| --- | --- | --- |
| ReactiveDB, data files | Yes | The time of the whole query |
| SQLite | No | The time of the whole query |
| PostgreSQL | Yes | Yes |
| MySQL, MariaDB | Yes | Yes |
| SQL Server | Yes | Yes |

For a SQLite table, right-click it and select **Analysis** > **Explain live reads** to see the plan of the query that repeats while an application watches the table.

## Build a dashboard

A dashboard shows numbers, charts and small tables from your queries and keeps them up to date. It can combine several sources.

### Add a result

1. Run the query, and arrange the chart if you want one.
2. Select **Tools** > **Add to dashboard…**.
3. Choose the **Dashboard**. Type a new name to create one.
4. Enter a **Title**, and choose how to show the result in **Show as**:
   - **Number with trend** shows the first number in the last row. Earlier rows, or earlier values of a query with one row, become a small line.
   - **Chart** uses the settings of the visible chart.
   - **Table** shows the first 500 rows.
5. Select **Add tile**.

To watch the number of rows of a table, right-click the table and select **Analysis** > **Add row count to dashboard…**.

### Open a dashboard

Press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>B</kbd>, or select **Tools** > **Dashboard**. The dashboard that you used last opens, or the first one after you start the application.

To try it, add the row count of `readings`, and open the dashboard. Then run `DELETE FROM readings WHERE store_id = 1` in an editor, and return to the dashboard. The tile changes from 24,000 to 21,000 and shows **Down 3,000 from 24,000**. The sample database keeps this change until you close it.

### Add a tile on the dashboard

1. Select **Add tile**. On an empty dashboard, you can also select **Add the first tile**.
2. Enter a **Title**, and choose the **Source**.
3. Write the **Query**, or choose the query of an open editor in **Start with**.
4. Choose **Show as**. For a shared ReactiveDB database, enter a live query name such as `orders.open` in **Query**. Only queries advertised by the host can supply live tiles. For sources that use a timer, set **Refresh every (seconds)**.
5. Select **Add tile**.

A tile runs one query that only reads data. Anything else is refused.

![A dashboard with two charts and two numbers, one of which went down by 3,000](images/dashboard.png)

### Change, move and remove tiles

Select **Tile actions** (the three dots of a tile), or press <kbd>Tab</kbd> to go to the tiles and use the keys:

| Command | Keys | Action |
| --- | --- | --- |
| **Edit…** | <kbd>F2</kbd> | Change the title, the source, the query and the kind |
| **Chart options…** | | Change the chart |
| **Open the query** | <kbd>Enter</kbd> | Open the query in an editor. Press <kbd>F5</kbd> there to run it. |
| **Refresh now** | | Run the query of this tile |
| **Move and resize** > **Move earlier**, **Move later** | <kbd>Ctrl</kbd>+<kbd>Left</kbd>, <kbd>Ctrl</kbd>+<kbd>Right</kbd> | Change the order |
| **Move and resize** > **Wider**, **Narrower**, **Taller**, **Shorter** | <kbd>Shift</kbd>+<kbd>Right</kbd>, <kbd>Left</kbd>, <kbd>Down</kbd>, <kbd>Up</kbd> | Change the size |
| **Remove…** | <kbd>Delete</kbd> | Remove the tile after a question. The data stays unchanged. |

The arrow keys go from tile to tile. With the mouse, drag the title of a tile to another place, and drag its lower right corner to change the size.

Every change is saved at once.

### Know when tiles update

- Tiles of ReactiveDB databases update after every saved change.
- [Shared queries](sharing.md) receive current rows when the dashboard opens and pushed snapshots after commits. A slow tile may skip intermediate versions. While the connection is lost, the tile keeps its rows and says that they are earlier ones. Reconnecting restores the latest result. A tile whose shared query failed tries again after about ten seconds.
- Tiles of other sources run again after the chosen time, 30 seconds at first. From 2 seconds to one day is possible. A tile with a slow query waits longer.
- The button **Refresh every tile** (the round arrow) runs all queries now.
- While the dashboard is not visible, no query runs. It catches up when you return.

The lower edge of a tile shows the time of its last update. When something is wrong, the message appears in that tile only, and the last result stays visible. If its source is not open, select **Open source** in the tile.

### Keep several dashboards

The button with the name of the dashboard lists all of them. Select one to open it. **Dashboard actions** (the three dots beside **Add tile**) contains:

- **New dashboard…** and **Rename…**.
- **Export to a file…** writes a `.json` file that you can give to somebody else. It contains the queries and the names and locations of the sources, but no data and no passwords.
- **Import from a file…** adds a dashboard from such a file. Its tiles need the same sources. The queries of a file can only read data.
- **Delete dashboard…** removes the dashboard after a question. This cannot be undone, so export it first if you may need it again.

## What works with which source

| | Charts and summary | Profile | Plan | Dashboard |
| --- | --- | --- | --- | --- |
| ReactiveDB databases | Yes | Yes | Yes | After every change |
| Data files | Yes | Yes | Yes | By time |
| SQLite, PostgreSQL, MySQL, MariaDB, SQL Server | Yes | Yes | Yes | By time |
| ReactiveDB database links | Yes | No | No | Live queries update on commit |

## Limits

- A chart has at most 8 series. The remaining ones are left out or combined, and a note says so.
- Columns and bars show 50 groups, or 120 for dates and numbers. A donut shows 6 parts, a box plot 30 groups, and a heat map 40 × 40 cells. A note says when groups are combined or left out.
- A chart draws a line of any length, but condenses it to the width of the screen.
- **Chart**, **Summary** and **Profile** offer the first 200 columns.
- A chart on a dashboard uses the first 10,000 rows of its query. Group the rows in the query when there are more.
- A query on a dashboard stops after one minute.
