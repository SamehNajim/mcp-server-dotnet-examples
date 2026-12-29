# Contributing

Corrections matter most. If a claim is wrong or a fix has a gap, open an issue with a failing test or a short explanation.

New examples follow the existing pattern:

- A `Broken_` test shows the problem, and a `Fixed_by_` test shows the solution.
- Unsafe tools live in the test project, never in `src`.
- The guide says what the fix does not cover.

Run `dotnet test` before opening a pull request. Warnings are errors. Do not add secrets or real customer data.
