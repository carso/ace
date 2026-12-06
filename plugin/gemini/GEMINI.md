# ACE - Agent Context Engine

ACE provides deterministic, evidence-based repository intelligence through the
`ace` MCP server. Never guess impact or context when ACE can compute it —
always delegate to the ACE MCP tools instead of re-implementing their logic.

## Change impact analysis

Use before reviewing, committing or merging modified files, when asked "what
does changing X affect?" or "is this change risky?", when deciding which tests
to run, or when scoping regression testing for a diff range.

1. Call `ace_impact_analyze` with `repositoryPath` (the repository root) and
   `changedFiles` (repository-relative paths from the working tree, a diff
   range, or the user's list).
2. Read the structured result: `riskLevel` / `riskScore`, `changedComponents`,
   `affectedComponents` (direct + indirect), `affectedProjects`, `affectedApis`,
   `affectedTests` and the `evidence` trail (`source --relationship--> target`).
3. For test selection, call `ace_tests_affected` with the same inputs to get
   the affected test list with reasons.
4. For how much regression testing is needed, call `ace_regression_scope` —
   it combines impact + risk + affected tests into a recommended scope.
5. For deeper evidence when the `evidence` trail is insufficient:
   - `ace_relationship_path_find`: trace the shortest relationship path between a
     changed component and a suspect downstream component (default `maxDepth=3`);
     useful to confirm whether an apparent impact is real and which edges carry it.
   - `ace_graph_expand`: map the blast-radius around a high-risk node up to a chosen
     `depth` (default 2); filter by `relationshipTypes` (e.g. `Calls`, `DependsOn`)
     to isolate the most relevant edges.

## Repository context

Use when starting work in an unfamiliar repository or module, before modifying
a type/service, when asked "where is X?" or "how does X fit together?", or when
a task spans multiple layers (API → service → repository).

1. Call `ace_repository_analyze` with `repositoryPath` once per repository per
   session: file/source counts, languages, frameworks, projects, test projects.
2. For a focused task, call `ace_context_get` with `repositoryPath` and a
   `query` (symbol, file or topic). It returns prioritized items across 7 tiers
   (direct code → dependencies → impacted → tests → config → architecture →
   repository context), each with a reason for inclusion.
3. Complementary lookups:
   - `ace_code_search`: case-insensitive symbol search (name/substring).
   - `ace_dependencies_get`: outgoing dependencies of a symbol.
   - `ace_graph_query`: neighbors of a graph node id (with direction).
   - `ace_status`: index/graph health (versions, staleness, failed files).
4. Relationship-graph tools (ACE-DC-001 — 5 additions):
   - `ace_graph_get`: full renderer-neutral graph snapshot (`{metadata, nodes[], edges[]}`); filter by `project`, `nodeTypes`, `relationshipTypes`.
   - `ace_node_get`: fetch a single node by exact `nodeId`; unknown ids return `{found:false}` (typed empty, not an error).
   - `ace_relationships_get`: relationships of a node (`direction`: `Incoming` | `Outgoing` | `Both` [default]); optional `relationshipTypes` filter; result may carry `truncated:true`.
   - `ace_graph_expand`: bounded BFS from a node (default `depth=2`); returns `{nodes[], edges[], depthReached, truncated}`; filter by `relationshipTypes`, `project`.
   - `ace_relationship_path_find`: shortest relationship path between `fromId` and `toId` (default `maxDepth=3`); returns `{found, nodeIds[], relationships[]}`.

## Notes

- Heuristic edges carry `confidence` < 1.0 and `evidence`; prefer observed
  facts when summarizing results.
- If git is unavailable or the folder is not a repository, pass explicit file
  lists instead of diff ranges.
- ACE indexes lazily on first use per repository and updates incrementally;
  no manual warm-up is required.
- Slash commands: `/impact` (change impact) and `/regression` (regression
  scope) wrap these tools for explicit invocation.