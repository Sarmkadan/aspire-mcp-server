# Contributing

## Build and test

```bash
dotnet build
dotnet test
dotnet format --verify-no-changes
```

Warnings are errors and code style is enforced at build time, so a green `dotnet build` means the code is also formatted correctly.

## Pull requests

1. Branch from `main`: `feat/<topic>`, `fix/<topic>`.
2. Keep PRs small and focused; one behavior change per PR.
3. Add or update tests for every change in `src/`.
4. Public API changes need XML docs and a README update if user-facing.
5. Use conventional commit messages: `feat:`, `fix:`, `test:`, `docs:`, `chore:`.
6. Make sure `dotnet build` and `dotnet test` pass locally before opening the PR.

## Reporting issues

Include the Aspire version, .NET SDK version (`dotnet --info`), the MCP client you are using, and a minimal AppHost that reproduces the problem.
