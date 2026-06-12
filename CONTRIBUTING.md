# Contributing to MeteoStation

Thank you for considering contributing.

## How to Contribute

1. Create a scoped branch from `main`, for example `feature/<scope>-<summary>` or `fix/<scope>-<summary>`.
2. Run `dotnet run Build.cs format` to restore local tools (CSharpier) and normalize formatting.
3. Ensure the repository passes:

   ```shell
   dotnet run Build.cs build Release
   dotnet run Build.cs -- test -c Release
   dotnet run Build.cs format check
   ```

5. Push the branch and open a draft pull request against `main`.

## Reporting Issues

Use GitHub Issues for bugs and feature requests.
