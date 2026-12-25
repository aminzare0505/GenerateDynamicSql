# GenerateDynamicSql Product Architecture

Last updated: 2026-12-21

## 1. Purpose and Scope

This document records the confirmed long-term product vision, platform
strategy, architectural boundaries, development priorities, and functional
requirements for GenerateDynamicSql. It is a documentation-level product
architecture. It does not claim that planned capabilities are implemented.

Status labels used in this document:

| Label | Meaning |
| --- | --- |
| **Implemented** | Present in the current repository and covered by the existing technical documents. |
| **Partially implemented** | A foundation exists in the current SQL analysis or Phase 1 generator, but the full product capability is not complete. |
| **Planned** | Confirmed product direction; not implemented. |
| **Deferred** | Considered as a future possibility; not committed to a phase or implementation design. |

Current repository status: `GenerateDynamicSql` is a .NET 8 class library
built on `Microsoft.SqlServer.TransactSql.ScriptDom` `180.154.0`. It currently
contains the in-memory SQL analysis engine and the Phase 1 preservation-only
Dynamic SQL Generator for stored procedures. It does not yet contain Desktop,
Web, Application, or Infrastructure projects, a SQL Execution Engine, or a C#
Code Generator.

The detailed technical design of the current Dynamic SQL Generator remains in
`Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` and
`Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md`. The shared model contract remains in
`Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` and
`Docs/Ai/JOIN_USAGE_ANALYSIS.md`.

## 2. Product Vision

GenerateDynamicSql is intended to become a **SQL Engineering and Code
Generation Platform**. The platform will eventually combine SQL analysis,
generation, validation, optional execution, and multi-target code generation
around one shared analysis foundation.

Long-term product capabilities:

| Capability | Status | Current Boundary |
| --- | --- | --- |
| SQL Analysis Engine | **Partially implemented** | In-memory analysis of query/DML scopes, JOINs, predicates/fragments, and parameters exists. Full analysis coverage for every future generator input is not complete. |
| Dynamic SQL Generator | **Partially implemented** | Phase 1 Mode A (preservation-only `sp_executesql` wrapping of complete stored procedures) is implemented and hardened, subject to SQL Server runtime validation. Optional predicate generation, standalone queries, and structural refactoring are not implemented. |
| Stored Procedure to C# Code Generator | **Planned** | No C# generation implementation exists. It must reuse the shared SQL Parser, Shared SQL Analysis Engine, and Shared Analysis Model. |
| SQL Refactoring and Optimization Assistant | **Planned / Deferred** | No JOIN removal, column removal, predicate optimization, or other structural rewriting is implemented. Structural changes require explicit approval and dependency analysis. |
| SQL Dependency Analysis | **Partially implemented** | Existing analysis records query scopes, tables, aliases, JOIN usage, and some derived-table correlation/dependency signals. A complete dependency graph and full dependency analysis are planned. |
| SQL Validation and Diagnostics | **Partially implemented** | Phase 1 provides request/model validation, eligibility gates, generated-script reparse, inner-SQL reparse, and structured diagnostics. Broader product-wide validation and diagnostics are planned. Parsing is not semantic proof. |
| Optional SQL Execution | **Planned** | No database connection or SQL execution exists in the current repository. Execution is a separate future layer and never implicit in generation. |
| Batch processing and project-level generation profiles | **Planned** | The current generator API handles a single request. Project-level profiles, batch processing, and controlled approval workflows are future capabilities. |

Future capabilities must not be presented or treated as already implemented.
The current Phase 1 generator remains preservation-only until future phases
are explicitly designed, approved, implemented, and validated.

## 3. Platform Strategy

The product must support both:

- **Desktop application**
- **Web application**

Both experiences must use a shared, independent **Core Engine**. The Desktop
ecosystem may later include a Visual Studio integration; that integration is a
possible future option, not a committed requirement.

### Core Engine Independence

The Core Engine must not depend on:

- Desktop UI
- Web UI
- Blazor or ASP.NET
- Database connections
- A specific execution provider

SQL parsing, SQL analysis, shared analysis model types, generators,
validation, and generation diagnostics must remain usable without a UI,
network connection, database connection, or execution driver.

### Initial Implementation Structure

The initial implementation should remain in the existing project structure.
Introduce logical architectural boundaries first; do not prematurely split the
solution into multiple projects. The layers and folders described in Section
4 are logical responsibilities and dependency rules, not a requirement to
create separate assemblies now.

## 4. Development Priority

The confirmed development order is:

1. **SQL Generator** — first product capability to complete and stabilize.
   Phase 1 is implemented and hardened but still requires SQL Server runtime
   validation and future product work.
2. **SQL Analysis Engine improvements required by the generators** — extend
   the shared analyzer/model only where the SQL Generator and future C#
   Code Generator genuinely need reusable SQL analysis information.
3. **SQL Execution Engine** — separate, explicit execution capability for
   Build & Execute workflows and deployment/execution boundaries.
4. **C# Code Generator** — stored procedure to strongly typed C# data-access
   code, reusing the shared SQL Parser, Analyzer, and Analysis Model rather
   than implementing separate SQL analysis logic.
5. **Desktop and Web applications** — presentation experiences built on the
   shared Core Engine and Application Layer.
6. **Enterprise and commercial capabilities** — deployment profiles,
   enterprise controls, batch processing, auditability, and commercialization
   capabilities.

The C# Code Generator must reuse the shared SQL Parser, Analyzer, and Analysis
Model. It must not introduce a second SQL analysis implementation.

## 5. High-Level Architecture

```text
GenerateDynamicSql Platform
│
├── Presentation
│   ├── Desktop Application
│   ├── Web Application
│   └── Future Visual Studio Integration
│
├── Application Layer
│   ├── Use Cases
│   ├── Request Orchestration
│   ├── Generation Profiles
│   └── Review and Approval Workflow
│
├── Core Engine
│   ├── SQL Parser
│   ├── Shared SQL Analysis Engine
│   ├── Shared Analysis Model
│   ├── Dynamic SQL Generator
│   ├── Future C# Code Generator
│   ├── Validation
│   └── Diagnostics
│
└── Infrastructure
    ├── SQL File Provider
    ├── SQL Server Metadata Provider
    ├── SQL Execution Provider
    └── File System Provider
```

### Layer Responsibilities and Dependency Direction

| Layer | Responsibilities | Dependency Direction | Current Status |
| --- | --- | --- | --- |
| **Presentation** | Desktop UI, Web UI, and optional future Visual Studio integration. Collects user requests, displays results/diagnostics, and hosts preview/diff and approval interactions. | Depends on the Application Layer. Must not contain SQL analysis or generation rules and must not depend directly on Core Engine internals or database providers. | **Planned** — no Desktop/Web UI exists. |
| **Application Layer** | Use-case orchestration, request construction, generation profiles, batch coordination, review/approval workflow, and selection of infrastructure providers through abstractions. Coordinates generation and execution without making them interchangeable. | Depends inward on Core Engine contracts and infrastructure abstractions. Must remain UI-framework independent. | **Planned** — current public pipeline is a Core Engine entry point. |
| **Core Engine** | SQL Parser; Shared SQL Analysis Engine; Shared Analysis Model; Dynamic SQL Generator; future C# Code Generator; validation; generation diagnostics. Pure in-memory analysis/generation components. | Must not depend on Presentation, Blazor/ASP.NET, database connections, or a specific execution provider. Generators depend on the shared Parser/Analyzer/Model; they do not depend on each other. | **Partially implemented** — SQL Parser, analysis engine/model, and Phase 1 Dynamic SQL Generator exist. C# generator is planned. |
| **Infrastructure** | SQL File Provider, SQL Server Metadata Provider, SQL Execution Provider, and File System Provider. Performs file I/O, metadata retrieval, and actual database deployment/execution behind explicit abstractions. | Implements provider interfaces consumed by the Application Layer or execution orchestration. Concrete infrastructure must not be required for pure generation. | **Planned** — no provider implementations exist in the current library. |

Important dependency rules:

- Presentation depends on Application Layer use cases, not on generator
  internals or SQL execution details.
- The Application Layer coordinates Core Engine operations and infrastructure
  providers; it owns workflow/approval/profile decisions rather than
  duplicating SQL analysis.
- The Core Engine has no UI, database-connection, or execution-provider
  dependency. When future generation requires SQL Server metadata, the
  metadata is obtained through infrastructure and supplied to the Core Engine
  as data/contract inputs.
- Both generators consume the same Shared SQL Analysis Engine and Shared
  Analysis Model. Neither generator depends on the other.
- The future SQL Execution Engine is a separate execution/orchestration
  responsibility using the Infrastructure SQL Execution Provider; execution
  concerns are not embedded in the SQL Generators or shared Analysis Model.
- Generating artifacts, deploying artifacts, and executing SQL are distinct
  operations (Section 10).

## 6. SQL Generator Requirements

The SQL Generator must eventually support two input types. Only the stored
procedure preservation path has a current implementation.

### 6.1 Stored Procedure — Primary Priority

**Input:** a complete SQL Server Stored Procedure.

**Output:** a dynamically generated Stored Procedure that preserves the
original procedure's external contract.

Preservation requirements:

- Procedure name and schema.
- Input parameter names and SQL types.
- Length, precision, scale, and supported modifiers.
- Default values.
- `OUTPUT` parameters.
- Return-value contract.
- Business logic.
- Result-set behavior, where supported.
- Relevant procedure-level settings and semantics.

If a construct cannot be safely preserved, the generator must fail closed and
report the reason rather than silently changing behavior.

**Current implementation status:** Phase 1 Mode A wraps a complete stored
procedure body in `sys.sp_executesql`, preserves original header/body/suffix
text byte-for-byte, transfers referenced scalar procedure parameters with
validated names/types/length/precision/scale/`OUTPUT`, and fails closed on
constructs that are not safely preserved (for example `RETURN`, unsupported
parameter kinds, unresolved variables, and scope-sensitive constructs). The
current implementation is preservation-only: it does not clean up unused JOINs,
omit optional predicates, optimize SQL, or return SQL for blocked constructs.
The full technical gate list and diagnostics are documented in
`DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` and `DYNAMIC_SQL_GENERATOR_USAGE.md`.
SQL Server runtime validation remains pending.

**Planned evolution:** future phases must close the return-value contract and
other unsupported-construct gaps with validated designs, continue to fail
closed when a construct cannot be proven safe, and add optional-predicate
generation under the rules in Section 7. Standalone query support is described
in Section 6.2.

### 6.2 Standalone Query — Future Capability

**Input:** a standalone SQL Query.

**Output:** a dynamically generated SQL Query.

The generator must keep the result as a standalone query and must not wrap it
in a Stored Procedure unless the user explicitly requests that output shape.

**Status:** **Planned** — not implemented. Current Phase 1 generation accepts a
stored procedure input only. Standalone-query generation must be designed as
an explicit future input/output mode, with the same fail-closed preservation,
parameterization, validation, and diagnostics principles as stored-procedure
generation.

### 6.3 Generation Artifact Boundary

Generating SQL or C# is an artifact-production operation. It does not deploy a
generated stored procedure and does not execute SQL. See Section 10 for the
Build Only vs Build & Execute boundary.

## 7. Optional Predicate Rules

This is a fundamental product rule for future dynamic SQL generation. It is
**not** implemented as automatic predicate omission in the current Phase 1
preservation-only generator.

### NULL-Only Empty-Parameter Policy

Only SQL `NULL` represents an empty optional parameter. The following values
are valid and must not cause a predicate to be removed:

- `0`
- `false`
- Empty string (`''`)
- Whitespace string (`' '`)
- Any other non-`NULL` value

Only confidently identified optional predicates may be conditionally omitted.

Example:

```sql
WHERE (@CustomerId IS NULL OR CustomerId = @CustomerId)
```

When `@CustomerId` is `NULL`, the optional predicate may be omitted. When
`@CustomerId` is non-`NULL` — including `0`, `false`, `''`, or `' '` — the
predicate must remain and the value must be passed as a SQL parameter.

Important restrictions:

- Do not classify every parameter-containing predicate as optional.
- Preserve Boolean precedence and logical semantics.
- Do not concatenate runtime values into SQL text.
- Do not modify unrelated predicates.
- Do not assume zero, false, empty strings, or whitespace mean `NULL`.
- Only predicates confidently identified as optional under the configured
  NULL-only policy may be considered for conditional omission.
- Non-selected or uncertain predicates must remain intact and parameterized.

### Current vs Future Status

- **Implemented now (Phase 1):** preservation-only Mode A. No predicate is
  removed automatically. The shared analyzer already recognizes a conservative
  candidate signal for the direct non-negated
  `@p IS NULL OR <predicate referencing @p>` pattern; existing
  `CanBecomeOptional`/`CanMakePredicateOptional` flags are review signals, not
  authorization to remove SQL.
- **Planned future behavior (Phase 2 direction):** confidently identified
  optional predicates may be conditionally omitted under a configured
  NULL-only policy. Before implementation, the product policy must be
  reconciled with the existing detailed Mode B design and its explicit
  authorization/review requirements in
  `DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`. No automatic optimization or
  predicate omission is implied for the current Phase 1 implementation.

## 8. JOIN and Structural Modification Policy

The product follows these approval rules:

| Modification | Policy |
| --- | --- |
| Omit a confidently identified optional `NULL` predicate | Allowed under the configured NULL-only policy |
| Remove a JOIN | Explicit user approval required |
| Remove a SELECT column | Explicit user approval required |
| Remove or modify other structural SQL elements | Explicit user approval required |

Even after user approval:

- Dependency analysis is mandatory.
- The resulting SQL must be validated.
- Approval alone does not guarantee semantic correctness.
- If dependencies cannot be established confidently, require manual review or
  reject the transformation.

The product must eventually provide a preview/diff and an approval workflow for
structural changes.

**Current status:** Phase 1 performs no JOIN removal, SELECT-column removal,
predicate rewriting, or other structural modification, regardless of unused or
optionality analysis flags. Future SQL Refactoring/Optimization Assistant and
structural generation capabilities are planned/deferred and must follow the
approval, dependency-analysis, validation, and fail-closed rules above.

## 9. Future C# Code Generator

**Status:** **Planned** — not implemented in the current repository.

The C# Code Generator must reuse the shared SQL Parser, Shared SQL Analysis
Engine, and Shared Analysis Model. It must not implement separate SQL analysis
logic.

### Input Sources

The generator should support:

- Reading Stored Procedures from SQL Server using an explicitly supplied
  connection.
- Reading Stored Procedure scripts from individual SQL files.
- Reading multiple Stored Procedures from a directory or project.

SQL Server connections and file access belong to Infrastructure providers.
The Core Engine consumes the resulting SQL text and shared analysis results.

### Generated Code

For each Stored Procedure, generate:

- A C# method named after the Stored Procedure.
- An input/request model based on its parameters.
- Output model(s) for supported result sets.
- Correct SQL-to-C# type mapping.
- Nullability and default-value handling.
- `OUTPUT` parameter support.
- `RETURN` value support.
- Optional asynchronous methods.
- Multiple result sets represented by separate output models where
  appropriate.

### Dynamic Query Construction

The generated C# method must eventually:

- Build the dynamic SQL according to the NULL-only optionality policy.
- Preserve non-`NULL` values such as `0`, `false`, `''`, and whitespace.
- Keep runtime values parameterized.
- Preserve required JOINs and dependencies.
- Support optional user-selected output columns.
- Analyze dependencies before proposing any structural SQL changes if the user
  selects fewer output columns.
- Require explicit user approval for JOIN removal or structural removal.

### Execution Providers

The architecture should allow future execution providers such as:

- ADO.NET
- Dapper

Generated C# code must not be coupled to Blazor, ASP.NET, or a particular UI
framework.

Build Only and Build & Execute must remain separate options for C# generation
and generated code workflows. Generated C# must keep artifact generation
independent from optional deployment/execution concerns.

### Prerequisites

C# generation depends on future shared Analysis Model improvements and
explicit designs for generated-code input/output models, SQL-to-C# type
mapping, result-set metadata, return-value metadata, and provider integration.
No C# generation code should be created until those contracts are designed
and approved.

## 10. Shared Analysis Model

Both generators must reuse the same analysis pipeline:

```text
SQL Source
    |
    v
SQL Parser
    |
    v
Shared SQL Analysis Engine
    |
    v
Shared Analysis Model
    |
    +--------------------------+
    |                          |
    v                          v
Dynamic SQL Generator     C# Code Generator
```

### Shared Pipeline Responsibilities

- **SQL Parser:** parses SQL source into ScriptDom AST nodes using the
  project's fixed parser baseline.
- **Shared SQL Analysis Engine:** performs reusable SQL structural analysis
  independent of either generator.
- **Shared Analysis Model:** immutable snapshot of reusable SQL structure,
  references, metadata, status/confidence, and source offsets.
- **Generators:** read the shared model and apply generator-specific
  eligibility, planning, construction, and validation. Generators must not
  mutate shared model instances, must not add generator-specific state to
  shared model types, and must not duplicate general parameter/scope discovery
  unnecessarily.

### Current Shared Model Capabilities

The current model (`SqlJoinUsageAnalysisResult` and `Models/Join/*`) supports:

- Query/DML scopes with parent/child relationships, root offsets, tables,
  aliases, exposed outer references, and shape flags.
- JOIN metadata including source kind, written identifiers, clause usage,
  DML target context, correlation signals, analysis status/confidence, and
  `RequiresManualReview` review signals.
- Predicate trees and fragments with direct referenced columns/parameters,
  ambiguity signals, status/confidence, and the conservative optional-predicate
  candidate signal for the supported direct `@p IS NULL OR ...` pattern.
- UPDATE/DELETE statement metadata, including named/table-variable targets,
  SET columns, and function-call SET clause signals.
- Parameter declarations (`ProcedureParameter`, `LocalVariable`,
  `TableVariable`, `ReferenceOnly`) with type/default/`OUTPUT`/nullability
  metadata, analyzed-clause usages, and predicate/fragment dependencies.
- Analysis status/confidence and source spans/offsets for scopes, predicates,
  fragments, and parameter usages.

Detailed semantics and limitations remain in
`Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` and
`Docs/Ai/JOIN_USAGE_ANALYSIS.md`.

### Known Gaps Relevant to Future C# Generation

Classified consistently with the analysis contract:

**Missing but essential before a general C# Code Generator implementation:**

- Result-set/column schema metadata (names, SQL types, nullability) for typed
  result mapping and multiple result-set models.
- Explicit procedure-parameter declaration order and declaration offsets.
- Complete parameter usage and statement/control-flow inventory beyond the
  analyzed query/DML clauses.
- `RETURN` and stored-procedure return-value metadata.
- TVP `READONLY`/table-type and cursor `VARYING`/type-kind flags for signature
  mapping (currently fail-closed in the Dynamic SQL path).
- Additional statement/control-flow and execution-scope metadata needed for
  full procedure-to-C# translation where the initial C# generator cannot fail
  closed.

**Missing but safely postponable for an initial fail-closed C# generator:**

- Full MERGE/INSERT target/column and `OUTPUT`-clause modeling.
- CTE/UNION lineage.
- Main-model temporary-table/transaction/cursor/error inventories.
- Module `ANSI_NULLS`/`QUOTED_IDENTIFIER` metadata and collation details.

**Other existing analysis boundaries:** INSERT target/column metadata, MERGE
semantics, `OUTPUT` clauses, CTE/UNION lineage, dynamic SQL string contents,
case-sensitive collation semantics, and execution-scope metadata not included
in the main model remain documented gaps.

### Separation of Shared and Generator-Specific Information

| Category | Contents | Location / Owner |
| --- | --- | --- |
| **Shared SQL analysis information** | SQL structure, scopes, tables/aliases/source kinds, JOINs, predicate trees/fragments, optionality candidate signals, parameter declarations/metadata/usages, DML metadata, dependencies/references, analysis status/confidence, and source offsets. | Shared Analysis Engine / Analysis Model; reusable by both generators. |
| **Dynamic SQL generator-specific information** | Dynamic SQL request/options/procedure metadata, body span/expected hash, module SET-option metadata, caller-permission acknowledgement, eligibility gates, dynamic-SQL modes, wrapper/literal encoding, `sp_executesql` parameter-definition/binding plans, dynamic-SQL source mappings, diagnostics, and generation results. | Dynamic SQL Generator; generator-specific models/namespaces; not part of the shared model. |
| **C# generator-specific information** | C# method/request/output model naming and shapes, SQL-to-C# type/nullability mapping conventions, async variants, ADO.NET/Dapper provider integration, C# formatting/compilation validation, C# diagnostics, and C# generation results. | Future C# Code Generator; not part of the shared model. |
| **Execution-provider-specific information** | Connection/profile selection, credentials, provider choice, command timeouts/cancellation, transaction policy, permissions/auditing, deployment/execution status, runtime results, rows affected, and runtime output-parameter values. | Application/Execution orchestration and Infrastructure providers; not part of the shared model. |
| **UI/application-specific information** | Screen state, selected columns, diff preview presentation, approval workflow state, generation profiles, and user review decisions. | Presentation / Application Layer; not part of the shared model. |

**Architectural rule:** do not put generator-specific, execution-provider-
specific, or UI-specific state into the shared Analysis Model without a clear
architectural justification. If a future improvement belongs in the Analyzer or
Analysis Model, design and approve it separately as reusable SQL analysis,
keeping the model independent of both generators.

## 11. Build Only and Build & Execute

The product must support both operating modes.

### Build Only

- Generate SQL or C# code.
- Return generated artifacts and diagnostics.
- Do not connect to a database.
- Do not execute SQL.
- Do not deploy generated Stored Procedure scripts.

### Build & Execute

- Execute only when explicitly requested by the user.
- Use a separate execution layer.
- Require an explicit connection/profile.
- Support parameterized execution.
- Provide timeout and cancellation support.
- Consider transaction handling, permissions, auditing, and execution
  restrictions.

### Three Distinct Operations

The product must preserve the distinction between these operations:

1. **Generate** a `CREATE`/`ALTER` Stored Procedure script (or other artifact).
2. **Deploy** that script to a SQL Server database.
3. **Execute** the Stored Procedure with parameters.

These operations must never be treated as interchangeable.

- Generating a Stored Procedure must not automatically deploy it.
- Generating SQL must not automatically execute it.
- Generation and execution must remain independent architectural
  responsibilities.
- Deployment is also distinct from execution; a deploy operation requires an
  explicit deployment action and connection/profile.
- The Core Engine's analysis/generation path must not acquire a hidden
  database or execution-provider dependency to support Build & Execute.

**Current status:** Phase 1 is **Build Only**. The current repository performs
no database connection, deployment, or SQL execution. The SQL Execution Engine,
deployment workflow, profiles, timeouts/cancellation, transaction/audit
controls, and explicit Build & Execute experience are **planned** for later
phases.

## 12. Enterprise and Deployment Strategy

The long-term intention is to support:

- Self-hosted/on-premises deployments.
- Hosted/cloud deployments.
- Enterprise environments.
- Configurable generation profiles.
- Batch Stored Procedure processing.
- Auditability and controlled approval workflows.

These are product direction items, not immediate implementation requirements.
They depend on the Core Engine/Application/Infrastructure separation, explicit
generation profiles, controlled review/approval workflows, and separate
execution-provider integration. No enterprise deployment or execution
implementation exists in the current repository.

## 13. Roadmap

The product roadmap is phased at the platform level. Detailed technical
implementation phases for the Dynamic SQL Generator (including Mode A, deferred
Mode B, and deferred Mode C) remain documented in
`DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`; those detailed phases are distinct
from this product-level roadmap.

| Phase | Focus | Status |
| --- | --- | --- |
| **Phase 0** | Product architecture and requirements — confirmed decisions documented. | **Documented** (2026-12-21); no implementation implied. |
| **Phase 1** | Preservation-only Dynamic SQL Generator — complete-stored-procedure `sp_executesql` wrapping; hardening review completed. | **Implemented (Mode A, preservation-only), subject to SQL Server runtime validation.** Mode B/C, optional predicate omission, optimization, and C# generation are not implemented. |
| **Phase 2** | SQL Server runtime validation and NULL-based optional predicate generation. | **Planned.** Runtime validation of Phase 1 is the next validation step. NULL-only optional predicate generation requires detailed design alignment with the existing deferred Mode B design and approval/preview workflow; no automatic predicate omission is implemented now. |
| **Phase 3** | SQL Execution Engine and explicit Build & Execute workflow. | **Planned.** Separate execution layer, explicit connection/profile, parameterized execution, timeouts/cancellation, transaction/permission/audit considerations, and distinct deployment vs execution operations. |
| **Phase 4** | Shared Analysis Model improvements. | **Planned.** Targeted reusable improvements needed by the SQL Generator and future C# generator (result-set/schema metadata, complete usage/statement/control-flow inventory, parameter declaration offsets/order/flags, RETURN metadata, documented DML/analysis gaps). |
| **Phase 5** | C# Code Generator. | **Planned.** Stored-procedure-to-C# method/request/output models, type mapping, nullability/defaults, OUTPUT/RETURN support, optional async, NULL-only dynamic query construction, parameterization, dependency-aware structural proposals, ADO.NET/Dapper provider options, separate Build Only / Build & Execute. |
| **Phase 6** | Desktop and Web applications. | **Planned.** Shared Core Engine, Application Layer orchestration/profiles/workflows, and independent presentation clients. Optional future Visual Studio integration remains uncommitted. |
| **Phase 7** | Enterprise capabilities and commercialization. | **Planned / Direction.** Self-hosted/cloud deployments, enterprise controls, configurable profiles, batch processing, auditability, controlled approval workflows, and commercial capabilities. |

Standalone query generation is a **planned future SQL Generator capability**
(Section 6.2) and is not yet assigned to a committed implementation phase.
It must remain a standalone query and must not be wrapped in a Stored Procedure
unless explicitly requested.

Possible future capabilities, not committed to immediate scope:

- SQL Diff and change review.
- Dependency Graph.
- Batch generation.
- Execution Plan Analysis.
- Performance Benchmarking.
- Schema Change Detection.
- Regression Comparison.
- CI/CD Integration.

These are exploratory/future capabilities; do not implement or claim them
without a separate scoped task. Reparse or structural validation is not
semantic equivalence, and planned validation or benchmarking work must not be
described as proving SQL Server runtime equivalence.

## 14. Relationship to Existing Technical Documentation

| Document | Role |
| --- | --- |
| `Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md` | This product-level architecture: vision, platform strategy, priorities, layers, product rules, future generator requirements, shared/generator-specific boundaries, roadmap, and future capabilities. |
| `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` | Detailed technical architecture for the stored-procedure Dynamic SQL Generator: current Phase 1/Mode A design, Mode B/C proposals/deferrals, eligibility gates (Section 8A), validation, and technical implementation phases. |
| `Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md` | Implemented Phase 1 developer usage, public API, wrapper behavior, diagnostics, validation guarantees, and limitations. |
| `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` | Shared Analysis Model contract and documented readiness/gaps for Dynamic SQL and future C# generators. |
| `Docs/Ai/JOIN_USAGE_ANALYSIS.md` and `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md` | Detailed analyzer/model semantics, supported constructs, field interpretation, and extension guidance. |
| `Docs/Ai/PROJECT_CONTEXT.md` | Current repository orientation, implementation status, layout, working rules, and documentation index. |
| `Docs/Ai/CHANGELOG.md` | Chronological implementation and documentation history. |

### Recorded Reconciliation Notes

- The product roadmap in this document does not supersede the detailed
  technical gates, safety decisions, or implementation history in the
  Dynamic SQL Generator architecture. Current implementation remains governed
  by those technical documents.
- The NULL-only optional predicate product rule (Section 7) is a future
  product requirement. Before implementing automatic optional predicate
  omission in Phase 2, it must be reconciled with the existing detailed Mode B
  authorization/design requirements in
  `DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`. Existing candidate flags remain
  review signals only, and Phase 1 performs no predicate removal.
- The logical layered architecture does not create new projects, a shared
  generation framework, or cross-generator coupling. The existing decision
  that the two generators share only the Analysis Model and remain independent
  consumers is preserved.
- Standalone-query input/output, SQL Execution Engine, Build & Execute,
  Desktop/Web UI, C# generation, and enterprise capabilities are planned or
  future capabilities and are not implemented in the current repository.
