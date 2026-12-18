# CSV schema inference

Pass SQL and a cancellation token to QueryCsvAutoAsync to infer a schema without converters. The bounded 65,536-character sample selects Boolean, Int64, Double, ISO date/time, or text. Mixed numeric columns promote to Double; incompatible sampled types fall back to text. Null fields bypass conversion.

A first row containing text where subsequent data contains typed values is treated as a header. Otherwise names are column0, column1, and so on. Use the explicit converter overload for ambiguous text-only headers or a prescribed schema. Values after the sample must fit the sampled schema. Caller readers remain open.
