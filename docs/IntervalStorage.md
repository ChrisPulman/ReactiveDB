# Storing intervals

Declare INTERVAL columns or nested INTERVAL[] columns to store months, days and microseconds independently. Checkpoints and journal entries retain these components by writing invariant interval text and converting that text through the stored column declaration on recovery.

Null values, null list elements and empty nested lists survive reopening and checkpoint consolidation. Month values remain calendar months rather than being converted to a fixed number of days.
