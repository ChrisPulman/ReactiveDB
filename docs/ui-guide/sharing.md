# Share databases and use shared ones

Share an open ReactiveDB database so that other people and programs can run queries and commands that you choose. In the same application you can connect to databases that others share with you.

The person who shares the database is the owner. Everybody who uses it is a client. Clients never see the file and never send SQL: they ask for an operation by its name and receive the rows. An operation is a query, which returns rows, or a command, which changes the database. Both sides prove their identity with certificates, which the application creates for you, and the connection is encrypted.

You can share ReactiveDB databases, also those in memory. SQLite files, servers and data files cannot be shared. To share their data, copy it to a ReactiveDB database first.

## Share a database

1. Select **Try sample data** on the start page.
2. Select **Database** > **Maintenance** > **Share this database…**. You can also right-click **sample shop 1** and select the same entry.
3. In **Tables that others can read**, select the tables. **All** and **None** select all or none of them. Each selected table becomes a query such as **orders.list**.
4. In **Who can connect**, keep **Programs on this computer** to try it, or choose **Computers in your network**.
5. Keep the **Port**. The form suggests one that is free.
6. For a database file, select **Share it again whenever it is opened on this computer** if you want sharing to start by itself.
7. Select **Share**.

With the keyboard, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, type `share`, and press <kbd>Enter</kbd>. In the list of tables, move with the arrow keys and press <kbd>Space</kbd> to select. Press <kbd>Enter</kbd> to share.

The section **Share** opens and says **sample shop 1 is shared**. It shows the **Address** and the **Fingerprint** of your computer, and **Copy** beside them copies the complete text. Now [invite someone](#invite-someone).

To come back to the section later, select **Database** > **Maintenance** > **Share this database…** again.

![Section Share with the address, the fingerprint and the list of operations](images/share-section.png)

Sharing works while the application runs and the database is open. The operations and clients of a database file are kept on this computer for the next time. Those of a database in memory are forgotten when it closes.

If other computers cannot connect, the firewall of your computer probably blocks the port. The section shows what to allow on your system. Your router needs no change as long as the clients are in the same network.

## Invite someone

1. In the section **Share**, select **Clients**, and then **Invite someone…**.
2. Enter the **Name of the person or program**.
3. In **Can use**, choose **Every operation, also those added later**, or **Only the selected operations**. With the second one, select the operations in **Allowed operations**.
4. In **Address of this computer**, choose the address that the client can reach. You can type another one, for example a public name.
5. In **Access ends after**, choose how long the invitation is valid.
6. In **Files**, keep **One invitation file for ReactiveDB**.
7. Keep the suggested **Password of the file**, or enter your own one with at least 8 characters.
8. In **Save as**, choose where to save the file.
9. Select **Create invitation**.

A message shows where the file is, and shows the password once more. Select **Copy password** if you need it. Send the file to the person, and tell the password in another way, for example by telephone. The application does not store the password. If you lose it, remove the client and invite it again.

The new client is in the list, and **Latest request** shows when it asked for something. **State** shows one of these words:

- **Valid**: the client can connect.
- **Connected**: one of its requests is running now.
- **Expires in** a number of days, or **Expired**: invite the client again.
- **Withdrawn**: you have [withdrawn its access](#change-or-withdraw-the-access-of-a-client).
- **Invite again**: you have replaced the certificate authority, so the old invitation does not work any more.

![Dialog to invite Ada, with the operations she can use, the address and the password of the file](images/share-invite.png)

## Connect to a shared database

You need the invitation file, which ends in `.rdblink`, and its password.

1. Select **Open** > **Connect to a shared database…**, and choose the file in **Invitation file**. You can also drop the file on the window. With the keyboard, press <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, type `shared`, and press <kbd>Enter</kbd>.
2. Enter the **Password of the file**.
3. Select **Test connection** to check the address, both identities and your access. The answer appears below the fields.
4. Select **Connect**.

The shared database appears in the explorer with the words **Shared database**. Below it are the operations that you can use, with their descriptions.

- Clear **Remember this connection on this computer** if other people use your user account. When it is selected, you find the database below **Recent** and need no password the next time. Your certificate is stored where only your user account can read it.
- Enter **Other address** if the owner moved the database to another computer or port, for example `server.example.com:5480`.
- If the owner sends you a new invitation, connect with it in the same way. It replaces the connection that is open. The text of your editors returns in the new one.

![Dialog with an invitation file and its password](images/shared-connect.png)

### Connect with separate certificate files

The owner of a server program may send you certificate files instead of an invitation.

1. Select **Open** > **Connect to a shared database…**.
2. In **What you have received**, choose **Separate certificate files**.
3. Enter the **Host** and the **Port**.
4. In **Your certificate**, choose your `.pfx` or `.p12` file.
5. In **Certificate authority**, choose the `.crt` file of the owner. Leave it empty if your computer trusts the authority already, for example in a company.
6. Select **Check online if the certificate of the server was revoked** only if the authority offers this service. Certificates that ReactiveDB creates do not have it.
7. Enter the **Password of the file**, and select **Connect**.

### Forget a remembered connection

1. Select **Open** > **Forget a remembered connection…**.
2. Choose the **Connection**, and select **Forget**.

The certificate is deleted from this computer. To connect again, you need the invitation file and its password.

## Run a shared query or command

Double-click an operation in the explorer. With the keyboard, select it and press <kbd>Enter</kbd>. You can also right-click it and select **Run** with its name.

A query opens a page with its rows. You can sort, copy and export them like any other result. When the server advertises live-query support, shared query pages and dashboard tiles receive pushed full results directly. Their rows follow committed changes without polling. Servers without that support retain ordinary request mode.

A live query can read only the shared database itself. A query that also reads a database [attached](opening-sources.md) to it is not live: its page asks for the rows once, and **Run again** asks for them again. It cannot supply a dashboard tile.

- Press <kbd>F5</kbd> or select **Run again** to request rows in ordinary mode, or resume a stopped live query. A running live query already follows new snapshots.
- Press <kbd>Esc</kbd> or select **Cancel** to stop waiting or stop the live subscription. Run it again to resume.
- If the text above the rows says that the owner limits them, there may be more rows. Ask the owner for a higher limit or for a query with a narrower choice.

A command changes the shared database for everybody. Read the description in the question, and select **Run command** only if you want this. The message at the bottom shows how many rows changed. There is no undo.

When the connection is lost, the page tells you so, and the earlier rows stay visible. It tries again within a few seconds and shows the new rows as soon as the owner shares the database again. A dashboard tile marks its rows as earlier ones until then. If the owner ends a live query, select **Run again**.

The owner can replace a query by a command with the same name, or stop offering it. The page then shows **Not run** and the reason, also after an interruption. To run the command, open it from the explorer, which asks first. An export or a copy that needs the rows again does not run it either.

A command does not run again by itself. If its answer was lost, it may have been executed, even if the server answers again. Check the data before you run it again, or ask the owner, who sees the outcome in **Activity**. The same applies if you cancel a command after it was sent: the message then says that the command may have been executed. If the answer had already arrived, you see how many rows changed. **Canceled** alone means that it was not sent. If you cancel a query after it was sent, the message adds that the server may still finish the request.

![Rows of the shared query orders.list, with the operations of the shared database in the explorer](images/shared-query.png)

### Keep the rows in your own database

Select **Save in a source…** above the rows, and choose one of your open databases and a table. To [save the rows as a file](moving-data.md#export-rows), right-click the page tab and select **Export rows…**.

### Use operations in a script

Select the shared database and open an editor. Instead of SQL, write the names of the operations, with a semicolon between them, and press <kbd>F5</kbd>.

## Add a query or command for clients

The easiest way starts with a query that you have already tested:

1. Write and run the query in an editor. For example:

   ```sql
   SELECT store_id, count(*) AS orders FROM orders WHERE status = 'open' GROUP BY store_id;
   ```

2. Right-click the page tab, and select **Share this with others…**.
3. In **Name**, enter a name such as `orders.open`. Letters, digits, periods, hyphens and underscores are possible.
4. Enter a **Description**. Clients see it in their explorer, so say what the operation does.
5. Select **Save**.

You can also right-click a table and select **Share this with others…**, or select **Add operation…** in the section **Share**. There, **Start with** offers the tables, the queries of open pages, and **SQL that you type**.

The other fields:

| Field | Meaning |
| --- | --- |
| **Kind** | **Query: returns rows** or **Command: changes the database**. A command can contain several statements. They succeed or fail together, so `BEGIN` and `COMMIT` are not needed. |
| **SQL** | What runs. Clients do not see it. |
| **Largest number of rows** | Further rows are left out. The highest value is 100,000. |
| **Time limit in seconds** | A longer operation is stopped. The highest value is 3,600. |
| **Clients can run it** | Clear it to prepare an operation that nobody can use yet. |

Clients cannot send values, so an operation cannot contain parameters. Write fixed values, and say in the description which ones they are. To offer several values, add one operation for each.

One answer can hold at most 1 MiB. If a query returns more, choose fewer columns or a smaller number of rows.

![Form of the operation orders.open with its SQL, description and limits](images/share-operation.png)

### Test, change, turn off or remove an operation

Select the operation in the list **Operations**, and select one of these buttons. They are also in the menu that a right-click opens.

- **Test** runs it as a client would and shows the rows, their size and the time. It stops at the time limit. A command is undone after the test, so nothing changes. A command that cannot be undone, for example one that writes a file, is not tested.
- **Change…** opens the form again. You can also press <kbd>Enter</kbd>.
- **Turn off** stops clients from using it. **Turn on** allows it again.
- **Remove…** deletes it after a question. You can also press <kbd>Delete</kbd>. Your tables do not change.

Clients see new and changed operations after they select the source and press <kbd>F5</kbd>.

## See what clients do

In the section **Share**, select **Activity**. The list shows the latest 500 requests since the application was started, the newest first. It includes refused requests and the commands of clients with live queries: **Time**, **Client**, **Operation**, **Rows**, **Duration**, **Result** and **Address**. **Result** contains the reason when a request failed. Clients receive only a short message without details of your database.

- Select a request, and then **Show details** to read the complete result. You can also press <kbd>Enter</kbd> or double-click the request.
- Press <kbd>Ctrl</kbd>+<kbd>C</kbd> to copy selected rows.
- Select **Clear the list** to start with an empty list.

## Change or withdraw the access of a client

Select the client in the list **Clients**.

- **Change access…** changes its name and the operations that it can use. You can also press <kbd>Enter</kbd>. The change applies to its next request. Live queries of all clients reconnect for a moment, and continue with the new permissions.
- **Withdraw access…** closes its connection at once and refuses it from then on. To undo this, select **Restore access**.
- **Remove…** deletes the client. You can also press <kbd>Delete</kbd>. Its invitation does not work any more. To undo this, invite it again.

## Change who can connect

1. In the section **Share**, select **Settings…**.
2. Change **Who can connect**, the **Port**, or **Share it again whenever it is opened on this computer**.
3. Select **Save**.

A new port or a new choice of who can connect closes the present connections. If another program uses the new port, the database stays shared at the old one. After a change of the port, clients enter the new one in **Other address**, or you invite them again.

## Stop sharing

Select **Stop sharing** in the section **Share**, or **Database** > **Maintenance** > **Stop sharing** with the name of the database. If clients are connected, a question names them first. The operations and clients are kept, and **Start sharing** lets the clients connect again.

Closing a shared database, or the application, also stops sharing it. A question warns you: select **Stop sharing and close**, or **Cancel** to continue sharing.

### Forget how a database is shared

1. Select the database.
2. Select **Tools** > **Forget how this database is shared…**.
3. Select **Forget**.

The operations, the clients and the settings are deleted from this computer. No client can connect any more. This cannot be undone. The database itself does not change, because the application never stores any of this in it.

## Look after the certificates

You need this part only if a warning appears, if you move to another computer, or if your company gives you certificates.

A certificate is a digital identity card. Your certificate authority signs the cards: one for your computer and one for each client. Every card has a private key, which its owner keeps secret. The list **Certificates** in the section **Share** shows both certificates of this computer, until when they are valid, and their fingerprints. A fingerprint is a short form of a certificate. If a client reads the same fingerprint as you, it is connected to your computer and not to another one.

All shared databases of your user account use the same two certificates. The section warns you 30 days before one of them expires.

### Renew or replace certificates

1. Select **Certificates**, and then **Renew or replace…**.
2. In **What to do**, choose:
   - **Renew the certificate of this computer** when it expires soon, or when your computer has a new name. All invitations continue to work.
   - **Create a new authority and a new certificate** when somebody else may have your private keys. Every invitation of every shared database stops working, so invite all clients again. The list **Clients** shows **Invite again** for them.
   - **Use certificates from files** for certificates of another computer or of your company. Choose the **Certificate authority** and enter the **Password of the authority**. For **Certificate of this computer**, choose a file and enter the **Password of the certificate**, or leave it empty to create one from the authority.
3. Select **Replace**.

Connected clients have to connect again. An authority without its private key, which is a `.crt` file, cannot sign invitations. Then add the clients [by their certificates](#add-a-client-by-its-certificate).

### Export certificates

1. Select **Certificates**, and then **Export…**.
2. In **Certificate**, choose:
   - **Authority without its private key (.crt)**, which other programs need to recognize your computer. It contains no secret.
   - **Authority with its private key (.pfx)** or **This computer with its private key (.pfx)**, as a backup or to move to another computer.
3. For a `.pfx` file, write down the **Password of the file**. It is not stored.
4. Choose where to **Save as**, and select **Export**.

Whoever has a `.pfx` file and its password can act as your computer. Keep it in a safe place.

## Let another program connect

Other .NET programs connect with the class `DatabaseLinkClient` of ReactiveDB. The page [Secure database links](../SecureDatabaseLinks.md) describes it. Programs that need live results can opt into reactive mode with `ConnectReactiveAsync` and subscribe to an allowed query with `WatchQueryAsync` or `ObserveQuery`; see [reactive links](../ReactiveLinks.md). The owner still chooses the query and its access. Clients cannot subscribe to commands or send their own SQL.

A live query receives full snapshots of current rows. Slow consumers may skip intermediate versions, and reconnecting receives current state rather than missed changes. `ReconnectingDatabaseLink` restores query subscriptions but never retries commands. The version of a snapshot always belongs to its rows, also while the owner changes the database all the time. Queries that read an attached database cannot be watched, because that database has versions of its own. They can still be requested. After a connection fails during a command, check the resulting data before running it again.

1. [Invite](#invite-someone) the program, and choose **Certificate files for other programs (.pfx and .crt)** in **Files**.
2. Copy both files to the program. The `.pfx` file is its own certificate. The file that ends in `-authority.crt` is your authority.
3. Give the program the address, the port and the password that the message shows.

The program asks for `reactivedb.operations` to get the list of its operations. Names that start with `reactivedb.` are reserved.

### Add a client by its certificate

Use this when a client has a certificate already, for example because it uses another database of your computer.

1. Select **Clients**, and then **Add by certificate…**.
2. In **Certificate of the client**, choose its `.crt` file. It must not contain the private key, and your certificate authority must have signed it.
3. Enter the **Name**, and choose what it **Can use**.
4. Select **Add client**.

## When a connection does not work

| Message | What to do |
| --- | --- |
| **The server cannot be reached.** | The owner checks that the database is shared, that **Who can connect** is **Computers in your network**, and that the firewall allows the port. |
| **The connection ended before access was confirmed.** | The server refused the client certificate, or the sign-in took too long. The owner sees the reason in **Activity**. If the access has ended or was withdrawn, ask for a new invitation. |
| **The connection to** … **ended during TLS authentication.** | The connection broke off while both sides checked each other. Try again. If it happens again, the owner checks **Activity** for a timeout or a certificate problem. |
| **The identity of** … **could not be verified.** | Another computer answers at this address, or the owner created a new authority. Ask the owner for the present fingerprint and a new invitation. |
| … **failed on** … | The query failed. The owner sees the reason in **Activity**. Often it took longer than its time limit, or the answer is larger than 1 MiB. |
| **You stopped waiting before** … **confirmed** …, … **did not confirm** …, **The answer to** … **was lost** or **The answer of** … **cannot be read.** | The command may have been executed. Check the data before you run it again. The owner sees in **Activity** whether it was executed. If it failed, it often took longer than its time limit, or an open transaction of the owner blocked it. |
| … **is a command now, so it was not run.** | The owner has replaced the query by a command. Open it from the explorer if you want to run it. If the message says that an earlier request got no answer, check the data first. |
| … **does not offer** … **any more, so it was not run.** | The owner has removed the query, or this client may not use it any more. Ask the owner. |
| **Port** … **is used by another program.** | The owner chooses another **Port** in **Settings…**, or closes the other program. |
| **This client could never connect** … | Your certificate authority has not signed the certificate, or it has expired. Invite the client instead. |
| **The settings for sharing** … **are damaged** … | The owner shares the database again and invites the clients again. The message, which the section **Share** shows too, names a copy of the old file. |

## Limits

- A shared database can have 64 connections at the same time. Four operations run at the same time, and others wait.
- A live query cannot read an attached database.
- One answer holds at most 1 MiB and 100,000 rows.
- Clients see the operations, but no tables, columns or SQL of the database.
- Dates, times, numbers and binary values arrive with their types. Lists and structures arrive as text, and infinite numbers arrive empty.
- One database can be open in one program at a time, so another program on your computer also uses it as a client.
