---
artifact:        documentation
featureId:       ACE-DC-001
title:           Test Coverage & Traceability
traceability:    [REQ-DC001-60, REQ-DC001-61, REQ-DC001-62]
status:          revised (defect-fix: B-1 resolved)
---

# ACE-DC001 — Test Coverage & Traceability

This document is the REQ→test traceability table required by **REQ-DC001-60**. Every
requirement in the approved specification is mapped to at least one unit / integration
test actually present in `tests/`. The green gate for the feature is
`dotnet build Ace.sln -c Release` and `dotnet test Ace.sln -c Release` — both fully
green on the branch.

## 1. Test inventory (graph-related)

| File                                                            | Location | Tests (actual method names) |
|------------------------------------------------------------------|----------|-------------------------|
| `RelationshipGraphTests.cs`                                     | `tests/Ace.Core.Tests/Graph/` | `Create_ExposesGraphId_Metadata_Nodes_Edges`, `Create_TwoIdenticalBuilds_ProduceSameGraphId`, `Create_AddDuplicateNode_NoOp`, `Create_AddDuplicateEdge_DedupByIdentity`, `Create_UnknownEdgeEndpoint_ThrowsGraphIntegrityException`, `Create_UnknownSourceEndpoint_Throws`, `UnderlyingGraph_ReturnsSameReference`, `Queries_DoNotMutate_Snapshot`, `OutgoingOf_ReturnsAnnotatedEdges`, `IncomingOf_ReturnsAnnotatedEdges` |
| `RelationshipIdTests.cs`                                        | `tests/Ace.Core.Tests/Graph/` | `ComputeRelationshipId_SameInput_ProducesSameId`, `ComputeRelationshipId_DifferentSource_ProducesDifferentId`, `ComputeRelationshipId_DifferentTarget_ProducesDifferentId`, `ComputeRelationshipId_DifferentType_ProducesDifferentId`, `ComputeRelationshipId_Format_HasCorrectPrefixAndLength`, `ComputeRelationshipId_IsValidHex`, `TwoBuilds_SameRepo_IdenticalRelationshipIdSet`, `GraphId_ChangesWhenStructureChanges`, `NodeIds_RemainStable` |
| `GraphMetadataTests.cs`                                         | `tests/Ace.Core.Tests/Graph/` | `FreshlyBuiltGraph_AllFieldsNonNull`, `RepositoryRevision_NeverEmpty_GitFallback`, `SchemaVersion_Defaults_CurrentVersion`, `GraphId_StartsWithG_Prefix_Has16Hex`, `Create_EmptyRepositoryRevision_Throws`, `Create_EmptyAnalyzerVersion_Throws`, `Create_EmptyRepositoryRoot_Throws` |
| `GraphQueryServiceTests.cs`                                     | `tests/Ace.Core.Tests/Graph/` | `GetGraph_ReturnsAllNodesAndEdges`, `GetGraph_ProjectFilter_ReturnsSubset`, `GetGraph_NodeTypeFilter`, `GetGraph_RelationshipTypeFilter`, `GetNode_KnownId_ReturnsNode`, `GetNode_UnknownId_ReturnsNotFound`, `GetIncomingRelationships_*`, `GetOutgoingRelationships_*`, `GetDependencies_*`, `GetDependents_*`, `ExpandNode_Depth2_ReturnsSubgraph`, `ExpandNode_MaxVisitsTruncation`, `ExpandNode_RelationshipTypeFilter_OnlyFollowsSpecified`, `FindRelationshipPath_*`, `Queries_DoNotMutate_UnderlyingGraph` |
| `PathFindingTests.cs`                                           | `tests/Ace.Core.Tests/Graph/` | `FindPath_AdjacentNodes_SingleHop`, `FindPath_ThreeHopChain`, `FindPath_Unreachable_ReturnsNotFound`, `FindPath_EveryEdgeCarriesEvidence`, `FindPath_EveryEdgeCarriesRelationshipId`, `FindPath_MaxVisitsTruncation`, `FindPath_DirectedReverse` |
| `GraphPersistenceMetadataTests.cs`                              | `tests/Ace.Core.Tests/Graph/` | `Save_WithMetadata_RoundTripsCorrectly`, `Save_LegacyFile_NoMetadataBlock_LoadsWithDefaults`, `LoadGraph_SchemaVersionMismatch_ReturnsNull`, `LoadGraph_AnalyzerVersionMismatch_ReturnsNull`, `LoadGraph_ForeignRepository_ReturnsNull`, `Save_EdgesSortedByRelationshipId`, `Save_Existing_ICodeGraph_Overload_StillWorks`, `TwoBuilds_UnchangedRepo_ByteEqualModuloBuiltAt`, `TwoBuilds_SingleGraphFile`, `Save_EdgeCount_MatchesPersistedArrayLength` |
| `VisualizationNeutralityTests.cs`                               | `tests/Ace.Core.Tests/Graph/` | Theory: `NoBannedVisualizationProperty` over all DTO types including `GraphEvidence`; `GraphEdgeView_HasExpectedProperties`, `GraphNodeView_HasExpectedProperties`. |
| `NoVisualizationDependencyTests.cs`                             | `tests/Ace.Core.Tests/Graph/` | `AceCoreCsproj_ContainsNoVisualizationPackage`, `DirectoryPackagesProps_ContainsNoVisualizationPackage`, `GraphSourceFiles_ContainNoBannedVisualizationTokens` (scans `Graph/*.cs` + `Models/*.cs`). |
| `GraphBuilderTests.cs`, `TransitiveClosureTests.cs`             | `tests/Ace.Core.Tests/Graph/` | Pre-existing + `BuildSnapshot_ProducesValidRelationshipGraph` (M-2). Confirms `GraphBuilder.Build` and `BuildSnapshot` output correct. |
| `AceEngineFacadeTests.cs` (additive section)                    | `tests/Ace.Core.Tests/Services/` | `Status_ExposesGraphIdRevisionAndSchemaVersion`; `GetGraphAsync_ReturnsMetadataAndRendererNeutralViews`; `GetNodeAsync_KnownId_Found_UnknownId_NotFound`; `GetDependenciesAndDependents_AreDuals`; `FacadeGetDependencies_MatchesGraphQueryServiceParity`; `ExpandNodeAsync_BoundedDepthAndTruncation`; `FindRelationshipPathAsync_ConnectedAndUnconnected`; `EndToEnd_BuildPersistReloadQuery_ExercisesFullPipeline`; `GetGraphAsync_ProjectFilter_RestrictsNodesAndEdges`; `IncomingAndOutgoingRelationships_CarryRelationshipIdsAndEvidence`; `LoadSession_WrongSchemaVersion_TriggersRebuildViaFacade` (M-1, N-3); `LoadSession_RevisionMismatch_MarksStaleAndRebuilds` (M-9); `LoadSession_CorruptGraphIntegrity_LegacyFlowsStillSucceed` (M-7); `BuildAndPersist_SingleGraphFileWrite` (M-8); **follow-up slice:** `GetRelationshipEvidenceAsync_KnownEdge_MatchesEdgeViewFields`, `GetRelationshipEvidenceAsync_UnknownRelationshipId_ReturnsNull`, `GetRelationshipEvidenceAsync_BlankRelationshipId_IsRejected` (Theory ×2, m-3), `LoadSession_FreshPersistedSnapshot_ReusesLoadedSnapshotWithoutRepersist` (N-1). |
| `RelationshipEvidenceTests.cs` *(new, follow-up slice)*          | `tests/Ace.Core.Tests/Graph/` | `ToEvidence_ProjectsEdgeFieldsAndEndpointIds`, `ToEvidence_PrefersAnnotatedRelationshipId`, `ToEvidence_IsDeterministic`, `ToEvidence_NullArguments_Throw`, `GetRelationshipEvidence_KnownId_ReturnsProjectionMatchingEdge`, `GetRelationshipEvidence_UnknownId_ReturnsNull`, `GetRelationshipEvidence_BlankId_IsRejected` (Theory ×2), `GetRelationshipEvidence_QueriesDoNotMutateSnapshot` (m-3). |
| `AceEngineFacadeSnapshotTests.cs` *(new, follow-up slice)*       | `tests/Ace.Core.Tests/Services/` | `BuildSnapshotSafely_DanglingEdge_ReturnsNullSnapshotAndNullQuery`, `BuildSnapshotSafely_ValidGraph_ReturnsSnapshotAndBoundQuery` (N-2, via a `DanglingEdgeGraph : ICodeGraph` fake). |
| `AceEngineFacadeLoggingTests.cs` *(new, follow-up slice)*        | `tests/Ace.Core.Tests/Services/` | `FacadeGraphQuery_EmitsStructuredAceOperationLog`, `FacadeGraphOperations_EmitDistinctAceOperationLabels`, `LoadSessionPath_EmitsEnsureIndexOperationLog`, `FacadeOperationLogs_DoNotCarryRevisionsContentHashesOrSecrets` (m-14 / NFR-06, using `RecordingLogger<T>`). |
| `TestPathsFixtureIsolationTests.cs` *(new, follow-up slice)*     | `tests/Ace.Core.Tests/` | `CopyDirectory_SkipsStrayArtifactDirectories`, `CopyDirectory_PollutedFixtureClone_LeavesNoAceGraphArtifact`, `LoadSession_FixtureCloneOfPollutedSource_ReportsFreshSession` (DEF-001). |
| `RecordingLogger.cs` *(new test infra, no tests)*                | `tests/Ace.Core.Tests/` | In-memory `ILogger<T>` sink (list/queue-capturing, no new packages) used by the logging and snapshot tests. |
| `McpServerIntegrationTests.cs` (additive tool list + smoke)     | `tests/Ace.Mcp.Integration.Tests/` | `ListTools_ReturnsTheExpectedAceToolSet` (17 tools); pre-existing tool shapes unchanged. |
| `EndToEndTests.cs` (existing)                                    | `tests/Ace.Mcp.Integration.Tests/` | Pre-existing scenarios still pass (regression assertion). |

## 2. Requirement → test matrix (Must tier)

| REQ           | Test class / method                                                            | Tier |
|---------------|---------------------------------------------------------------------------------|------|
| REQ-DC001-01  | (assessment doc — no code test)                                                 | Must |
| REQ-DC001-02  | `GraphQueryServiceTests` (no engine-output duplication); `RelationshipGraphTests` (wraps `ICodeGraph`) | Must |
| REQ-DC001-10  | `RelationshipGraphTests.Create_ExposesGraphId_Metadata_Nodes_Edges`              | Must |
| REQ-DC001-11  | `RelationshipGraphTests` (reuses GraphModel records; no new node/edge types)    | Must |
| REQ-DC001-12  | `GraphMetadataTests.FreshlyBuiltGraph_AllFieldsNonNull`; `AceEngineFacadeTests.Status_ExposesGraphIdRevisionAndSchemaVersion` | Must |
| REQ-DC001-13  | `NoVisualizationDependencyTests` (grep-clean); vocabulary alias in `RelationshipVocabulary.cs` | Must |
| REQ-DC001-14  | `RelationshipIdTests.NodeIds_RemainStable`                                       | Must |
| REQ-DC001-15  | `RelationshipGraphTests` (DiscoveryMethod alias verified via `OutgoingOf_ReturnsAnnotatedEdges`) | Must |
| REQ-DC001-16  | `AceEngineFacadeTests.IncomingAndOutgoingRelationships_CarryRelationshipIdsAndEvidence`; **follow-up slice (m-3, GraphEvidence wired):** `RelationshipEvidenceTests.ToEvidence_*` (4), `RelationshipEvidenceTests.GetRelationshipEvidence_*` (5 cases), `AceEngineFacadeTests.GetRelationshipEvidenceAsync_KnownEdge_MatchesEdgeViewFields` / `_UnknownRelationshipId_ReturnsNull` / `_BlankRelationshipId_IsRejected` | Must |
| REQ-DC001-17  | `RelationshipIdTests` (determinism, reproducibility, uniqueness)                | Must |
| REQ-DC001-20a | `RelationshipGraphTests.Create_AddDuplicateNode_NoOp`                            | Must |
| REQ-DC001-20b | `RelationshipGraphTests.Create_AddDuplicateEdge_DedupByIdentity`                 | Must |
| REQ-DC001-20c | `RelationshipGraphTests.Create_UnknownEdgeEndpoint_ThrowsGraphIntegrityException`| Must |
| REQ-DC001-21  | `GraphPersistenceMetadataTests.TwoBuilds_UnchangedRepo_ByteEqualModuloBuiltAt`   | Must |
| REQ-DC001-22  | `NoVisualizationDependencyTests`                                                 | Must |
| REQ-DC001-30  | `GraphQueryServiceTests` (operations 1–8); `RelationshipEvidenceTests.GetRelationshipEvidence_*` (operation 9, m-3) + `AceEngineFacadeTests.GetNodeAsync_KnownId_Found_UnknownId_NotFound` | Must |
| REQ-DC001-31  | `GraphQueryServiceTests` filters; `AceEngineFacadeTests.GetGraphAsync_ProjectFilter_RestrictsNodesAndEdges` | Must |
| REQ-DC001-32  | `GraphQueryServiceTests.ExpandNode_MaxVisitsTruncation`; `GraphQueryServiceTests.FindRelationshipPath_MaxDepth0_NotFound`; `PathFindingTests.FindPath_MaxVisitsTruncation`; `AceEngineFacadeTests.ExpandNodeAsync_BoundedDepthAndTruncation` | Must |
| REQ-DC001-33  | `GraphQueryServiceTests.Queries_DoNotMutate_UnderlyingGraph` (counts + reference-equality) | Must |
| REQ-DC001-40  | `GraphPersistenceMetadataTests.Save_LegacyFile_NoMetadataBlock_LoadsWithDefaults`| Must |
| REQ-DC001-41  | `GraphPersistenceMetadataTests.LoadGraph_SchemaVersionMismatch_ReturnsNull`; `GraphPersistenceMetadataTests.LoadGraph_AnalyzerVersionMismatch_ReturnsNull`; `AceEngineFacadeTests.LoadSession_WrongSchemaVersion_TriggersRebuildViaFacade` | Must |
| REQ-DC001-42  | `GraphPersistenceMetadataTests.TwoBuilds_SingleGraphFile`                        | Must |
| REQ-DC001-50  | `AceEngineFacadeTests` (typed DTO returns, no report types)                      | Must |
| REQ-DC001-51  | `McpServerIntegrationTests` (structured error envelope) + `ToolInvoker`           | Must |
| REQ-DC001-52  | `VisualizationNeutralityTests` (reflection ban list, incl. GraphEvidence)         | Must |
| REQ-DC001-53  | `docs/ACE-DC001-visualization-integration.md` + neutrality tests                 | Must |
| REQ-DC001-60  | **this file**                                                                    | Must |
| REQ-DC001-61  | Full `dotnet build/test -c Release` green (see §4)                              | Must |
| REQ-DC001-62  | `NoVisualizationDependencyTests` (csproj + Directory.Packages.props grep guard)  | Must |
| REQ-DC001-70  | Six files under `docs/` (see §3)                                                 | Must |
| NFR-01        | `GraphPersistenceMetadataTests.TwoBuilds_UnchangedRepo_ByteEqualModuloBuiltAt`   | Must |
| NFR-03        | Pre-existing `GraphBuilderTests` / `ImpactEngine` tests unchanged                | Must |
| NFR-06        | **Now automated (m-14):** `AceEngineFacadeLoggingTests.FacadeGraphQuery_EmitsStructuredAceOperationLog`, `FacadeGraphOperations_EmitDistinctAceOperationLabels`, `LoadSessionPath_EmitsEnsureIndexOperationLog`, `FacadeOperationLogs_DoNotCarryRevisionsContentHashesOrSecrets` | Must |
| NFR-07 / -09  | `RelationshipGraphTests` (O(deg) index built once); `GraphQueryServiceTests.ExpandNode_MaxVisitsTruncation` (bounded BFS) | Must |
| NFR-10        | `AceEngineFacadeTests.LoadSession_CorruptGraphIntegrity_LegacyFlowsStillSucceed`; **follow-up slice (N-2):** `AceEngineFacadeSnapshotTests.BuildSnapshotSafely_DanglingEdge_ReturnsNullSnapshotAndNullQuery` (defensive branch now reachable/tested) | Must |
| NFR-11        | `GraphPersistenceMetadataTests.LoadGraph_SchemaVersionMismatch_ReturnsNull`      | Must |
| NFR-13        | `AceEngineFacadeTests.Status_ExposesGraphIdRevisionAndSchemaVersion`             | Must |

## 3. Documentation deliverables (REQ-DC001-70)

| # | File | Design section |
|---|------|----------------|
| 1 | `docs/ACE-DC001-graph-domain-model.md`           | §1 |
| 2 | `docs/ACE-DC001-node-edge-conventions.md`        | §1.6, §2.2 |
| 3 | `docs/ACE-DC001-relationship-semantics.md`       | §1.5, §3.2 |
| 4 | `docs/ACE-DC001-api-contracts.md`                | §5 |
| 5 | `docs/ACE-DC001-persistence-strategy.md`         | §4 |
| 6 | `docs/ACE-DC001-visualization-integration.md`    | §5.4 |

Cross-links are added to `README.md` §Architecture and `docs/ACE_Plugin_User_Guide.md`
(additive edits).

## 4. Gate command outputs

Original T6/T7 gate (baseline `main` @ `8602869`):

- Build: `dotnet build Ace.sln -c Release` → **0 Warnings / 0 Errors** across all five
  projects (`Ace.Core`, `Ace.Cli`, `Ace.Mcp.Server`, `Ace.Core.Tests`, `Ace.Mcp.Integration.Tests`).
- Tests: `dotnet test Ace.sln -c Release` → all green (302+ tests).

Follow-up slice (`fix/ACE-DC-001-engineering-followups`, actually executed output):

- `dotnet build Ace.sln -c Release --nologo` → `Build succeeded.` / `0 Warning(s)` / `0 Error(s)`.
- `dotnet test tests/Ace.Core.Tests -c Release --nologo` →
  `Passed! - Failed: 0, Passed: 313, Skipped: 0, Total: 313` (baseline 290 + 23 new cases).
- `dotnet test Ace.sln -c Release --nologo` →
  `Passed! - Failed: 0, Passed: 313, Skipped: 0, Total: 313` (Ace.Core.Tests) and
  `Passed! - Failed: 0, Passed: 13, Skipped: 0, Total: 13` (Ace.Mcp.Integration.Tests)
  → **326 total, 0 failed, 0 skipped**.
- DEF-001 flakiness probe: 5 consecutive `dotnet test tests/Ace.Core.Tests -c Release --no-build`
  runs → `Failed: 0, Passed: 313, Skipped: 0` each time (no order-dependent leakage).

## 5. Notes on preserved assertions and follow-ups

- **No existing assertion was removed** in T6/T7. The single test rename is
  `ListTools_ReturnsExactlyTheTwelveAceTools` → `ListTools_ReturnsTheExpectedAceToolSet`
  with the expected list extended (permitted additive edit, required by T6 introducing the
  five new MCP tools).
- All pre-existing MCP tools (`ace_dependencies_get`, `ace_graph_build`, `ace_graph_query`)
  and CLI verbs (`init`, `index`, `status`, `analyze`, `impact`, `graph query`, `context`,
  `tests`, `regression`) continue to produce identical output shapes (REQ-DC001-02, NFR-03).
- **NFR-06 (operation labels)**: every facade method emits `ACE {Operation} repository=…`
  via `_logger.LogInformation`. This was previously only inspected by reading the source;
  follow-up m-14 closed it with the automated `AceEngineFacadeLoggingTests` sink-based suite
  (§1, §2), including a never-log guard for revisions/content hashes/secrets.

## 6. Follow-up slice coverage (engineering hygiene batch)

| Finding | Fix | Covering test(s) — all executed, all PASS | Result |
|---------|-----|--------------------------------------------|--------|
| DEF-001 | `TestPaths.CopyDirectory` skips `.ace`, `.git`, `bin`, `obj` at any depth (case-insensitive) and is public so the skip is provable without mutating the tracked fixture | `TestPathsFixtureIsolationTests.CopyDirectory_SkipsStrayArtifactDirectories`, `CopyDirectory_PollutedFixtureClone_LeavesNoAceGraphArtifact`, `LoadSession_FixtureCloneOfPollutedSource_ReportsFreshSession` | PASS (5/5 repeat runs) |
| m-3 | `RelationshipVocabulary.ToEvidence` + `GraphQueryService.GetRelationshipEvidence` (operation 9) + additive `AceEngineFacade.GetRelationshipEvidenceAsync` (`relationship_evidence_get`) | `RelationshipEvidenceTests` (8 methods / 9 cases) + `AceEngineFacadeTests.GetRelationshipEvidenceAsync_*` (2 methods / 3 cases) | PASS |
| m-14 / NFR-06 | `RecordingLogger<T>` in-memory sink (no new packages); `ensure_index` Debug/Info log on the session-load path already existed and is now asserted | `AceEngineFacadeLoggingTests` (4 methods) | PASS |
| N-1 | `LoadSession` reuses the persisted `loadedSnapshot` when no freshness gate fired — one normalization pass, no re-persist | `AceEngineFacadeTests.LoadSession_FreshPersistedSnapshot_ReusesLoadedSnapshotWithoutRepersist` (+ unchanged `SecondCallReusesCachedSessionWithoutRebuild`, `EndToEnd_BuildPersistReloadQuery_ExercisesFullPipeline`) | PASS |
| N-2 | Snapshot construction extracted into `internal static AceEngineFacade.BuildSnapshotSafely`, the single production call site of the `GraphIntegrityException` absorption, so the defensive branch is test-reachable | `AceEngineFacadeSnapshotTests.BuildSnapshotSafely_DanglingEdge_ReturnsNullSnapshotAndNullQuery`, `BuildSnapshotSafely_ValidGraph_ReturnsSnapshotAndBoundQuery` | PASS |
| N-3 | `LoadSession_WrongSchemaVersion_TriggersRebuildViaFacade` interpolates `GraphSchema.CurrentVersion` instead of hard-coding `1` (regex + assertion) | same test, strengthened | PASS |
| m-8 | **Not applicable as scoped.** No `GraphMetadataNormaliseRoundTrip` test and no `sharedJson` parameter exists anywhere under `tests/`; the real unused `sharedJson` parameters are in `src/Ace.Cli/Program.cs` (`BuildGraphGetCommand` / `BuildGraphExpandCommand`), which this task may only touch for an optional CLI verb. Left untouched — see report `specDeviations`. | n/a (nothing to remove; no behaviour change to test) | N/A |
| Optional MCP tool / CLI verb | **Deliberately not added.** `ace_relationship_evidence_get` would require editing the four `plugin/**/repository-context/SKILL.md` tool lists, which are outside `permittedFiles`; the facade + tests are the mandatory part. | `McpServerIntegrationTests.ListTools_ReturnsTheExpectedAceToolSet` still passes unchanged (17 tools) | PASS |
