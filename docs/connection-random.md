# Connection random streams

`SELECT setseed(0.42)` resets the database connection's `random()` stream. Finite seeds from -1 through 1 are accepted; NULL leaves the stream unchanged. Invalid seeds raise an error. The result of setseed is NULL.

Each random evaluation draws a fresh value in [0, 1). The stream continues across statements and catalog commits. Separate databases have independent streams. Calls are serialized within a connection; concurrent scheduling determines which caller receives each draw. Sampling operators retain their own sampling seeds.
