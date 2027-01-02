# Compile README examples

The [packaged example gate](api-compatibility.md#compile-documented-c-examples)
compiles the README and every top-level `docs/*.md` C# example on each
target. The standalone command below is useful for checking only the README
against an already built package.

From the repository root, pack the current library and pass the actual package to the checker:

```sh
dotnet pack src/ReactiveDB -c Release -p:MinVerSkip=true -p:Version=0.1.0-local -o artifacts/packages
dotnet run scripts/CheckReadme.cs -- artifacts/packages/ReactiveDB.0.1.0-local.nupkg
```

The checker compiles all 19 fenced C# blocks for both net10.0 and net11.0.
Block 1 is a program of its own. The checker preserves the inventory program (blocks 2–6) and the typed sales program
(blocks 7–14). The attachment, file, CSV, unnest and unpivot programs compile separately, with the imports from their respective fences.
Examples are never executed. All generated projects and the isolated package
cache live in a fresh temporary directory and are removed on success or failure.
ReactiveDB resolves exclusively from the supplied package; dependencies use NuGet.org.
A changed block count fails until the explicit context map is reviewed.

To exercise rejection, copy README.md outside the checkout, insert
`ThisDoesNotCompile();` into its first C# fence, then pass that file as the second
argument. The checker must return nonzero with block 1 and the failing framework
in its diagnostic. Removing or adding a C# fence must also return nonzero.

Verification on 2026-12-18 against locally packed ReactiveDB 0.1.0-readmesmoke:
all 17 blocks compiled on both target frameworks (12 isolated project builds,
zero warnings and errors). A copied README with an invalid statement inserted
into its first fence failed compilation and returned nonzero, identifying
blocks 1–5 on net10.0. The temporary projects were cleaned in both cases.
