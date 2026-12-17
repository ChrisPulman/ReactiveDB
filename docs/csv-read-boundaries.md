# CSV streaming input

`Csv.ReadAsync` preserves quoted fields across arbitrary reader boundaries, including doubled quotes and embedded CR, LF and CRLF characters. Outside quotes all three line endings terminate records, and CRLF forms one terminator. Empty input yields no rows; a terminal separator preserves the final null field. Unquoted empty fields are null, while quoted empty fields are empty strings.

Malformed quoting throws `FormatException`: quotes within unquoted text, nonseparator text after a closing quote, and an unfinished quoted field at end of input are rejected. Messages identify the one-based logical record and field; embedded line breaks do not advance the logical record number. Consumers may already have received preceding valid records when later input fails.

Cancellation is observed during reads and per character, including buffered records and end of input. The supplied reader remains open. Parsing does not impose a fixed record width or consume a header automatically.
