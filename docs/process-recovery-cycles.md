# Process interruption recovery cycles

The recovery probe alternates acknowledged WAL commits and completed paged checkpoints over four process reopen cycles. Each cycle commits matching credits and debits, stages another pair, signals readiness, and waits on standard input. The parent terminates the process only after both signals, verifies every committed pair and the absence of staged pairs, then repeats with subsequent writes to the recovered database. All gates use cancellation deadlines without sleeps.

These drills exercise process termination after acknowledged operations and completed checkpoints. They do not interrupt checkpoint publication internally or simulate machine power loss, device cache loss, torn sectors, or filesystem durability guarantees.
