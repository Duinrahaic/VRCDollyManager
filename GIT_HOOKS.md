# Git Hooks

## Install

From the repository root, run:

```bash
git config core.hooksPath .githooks
```

This applies to the clone and all of its worktrees. To remove it, run `git config --unset core.hooksPath`.

## Checks

`pre-commit`:

- rejects whitespace errors in staged changes;
- rejects staged C# files that `dotnet format whitespace` would change, and prints the command that fixes them.

Much of the existing code was never formatted. The first commit that touches one of those files has to format the whole file. `dotnet format` does not check `.razor` files.

`pre-push` builds the solution in Release configuration.
