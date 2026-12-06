---
name: ace-impact
description: Analyze change impact, risk and affected components/tests for the current repository using the ACE MCP tools. Invoke explicitly ($ace-impact) or when the user asks to analyze the impact of specific files or a diff range.
---

# Skill: ACE Impact (command equivalent of /impact)

Analyze the impact of a set of changed files (or the git working tree / a diff
range) in the current repository.

## Arguments

- `<files...>` (optional): repository-relative changed files.
- `--diff <range>` (optional): e.g. `HEAD~1..HEAD`.

When neither is given, the git working tree changes are used.

## Behavior

Invoke the `ace_impact_analyze` MCP tool with:

- `repositoryPath`: the current workspace root.
- `changedFiles`: the argument files, the files from `git diff --name-only <range>`
  when `--diff` is given, or the working-tree changes otherwise.

Then summarize the result for the user: risk level/score, changed components,
direct and indirect affected components, affected projects/APIs/tests and the
evidence trail. If the risk is High, recommend calling `ace_regression_scope`.

For deeper evidence when the trail is insufficient: call `ace_relationship_path_find`
between a changed node and a suspect affected node to confirm the real path, or
`ace_graph_expand` on a high-risk node to map its surrounding blast-radius.

## CLI equivalent

```text
ace impact <path> <files...> [--diff <range>] [--json]
```