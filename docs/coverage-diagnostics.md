# Coverage diagnostics

Run dotnet run scripts/VerifyCoverage.cs -- coverage.xml to require complete coverage. Validation failures identify the source filename and line number. Missing location metadata is explicitly labelled unknown. Location resolution occurs only on failure.

Run dotnet run scripts/TestCoverageGate.cs to verify valid reports and failure diagnostics.
