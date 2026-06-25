# Contributing to MeteoStation

Thank you for considering contributing.

## How to Contribute

1. Create a scoped branch from `main`, for example `feature/<scope>-<summary>` or `fix/<scope>-<summary>`.
2. Run `dotnet run Build.cs format` to restore local tools (CSharpier) and normalize formatting.
3. Ensure the repository passes:

   ```shell
   dotnet run Build.cs build Release
   dotnet run Build.cs -- test -c Release --timeout 10m
   dotnet run Build.cs format check
   ```

4. Push the branch and open a draft pull request against `main`.

## Commit Messages

Use Conventional Commits in the form `type(scope): description`, with lowercase type/scope and an imperative description, for example:

```text
docs(readme): clarify native aot publish flow
```

## Tests

Tests use TUnit on Microsoft.Testing.Platform. Do not use VSTest `--filter`; use `--treenode-filter` when running a subset:

```shell
dotnet run Build.cs -- test -c Release --treenode-filter "/*/*/OptionsValidationTests/*"
```

When forwarding option-style arguments through `Build.cs`, keep `--` immediately after `Build.cs` so the outer `dotnet run` does not consume test or publish options.

## Reporting Issues

Use GitHub Issues for bugs and feature requests.
