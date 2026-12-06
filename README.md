# ACE — Agent Context Engine

**Give AI coding agents a deeper understanding of your codebase.**

ACE is a local-first developer intelligence engine that helps AI coding agents understand software repositories, discover code relationships, analyse change impact and identify regression testing requirements.

Instead of relying only on files supplied to an AI agent, ACE provides structured, repository-aware context backed by code relationships and evidence.

**The idea: Help AI agents reason about software systems, not just read source code.**

---

## The Problem

AI coding agents can generate code quickly, but understanding an unfamiliar or complex codebase remains challenging.

They need to understand:

- How components depend on each other.
- Which services and APIs are affected by a change.
- Which tests should be executed.
- Where architectural dependencies exist.
- What the potential impact of a modification might be.

Without sufficient context, AI agents can overlook dependencies, introduce regressions or make changes that affect unrelated components.

## The Solution

ACE provides an intelligence layer between AI coding agents and software repositories.

It analyses repository structure, builds a code relationship graph and exposes structured intelligence through the Model Context Protocol (MCP).

AI agents can use this information to make better-informed development decisions.

## Architecture

```mermaid
flowchart TD
    A["AI Coding Clients"] --> B["MCP"]
    B --> C["ACE MCP Server"]
    C --> D["ACE Core Engine"]
    D --> E["Repository Discovery"]
    D --> F["Code Relationship Graph"]
    D --> G["Change Impact Analysis"]
    D --> H["Risk & Regression Analysis"]
    D --> I["Repository Context"]
    E --> J["Software Repository"]
    F --> J
    G --> J
    H --> J
    I --> J
```

ACE follows an **Engine First** architecture.

- **ACE Core:** Contains the repository intelligence and analysis capabilities.
- **MCP Server:** Exposes ACE capabilities to AI coding agents.
- **CLI:** Provides command-line access to the same intelligence engine.
- **Qoder Plugin:** Integrates ACE commands and skills into Qoder.

The MCP server and CLI are thin adapters over the same core engine.

### Relationship Graph Engine (ACE-DC-001)

The code relationship graph is built on a dedicated engine and query surface. See:

- [Graph domain model](docs/ACE-DC001-graph-domain-model.md)
- [Node and edge conventions](docs/ACE-DC001-node-edge-conventions.md)
- [Relationship semantics](docs/ACE-DC001-relationship-semantics.md)
- [API contracts (facade · MCP · CLI)](docs/ACE-DC001-api-contracts.md)
- [Persistence strategy](docs/ACE-DC001-persistence-strategy.md)
- [Visualization integration contract](docs/ACE-DC001-visualization-integration.md)
- [Test coverage & traceability](docs/ACE-DC001-test-coverage.md)

## Key Capabilities

| Capability | Description |
|---|---|
| Repository Analysis | Discover repository structure, languages, frameworks and projects. |
| Code Intelligence | Search symbols and explore code relationships. |
| Dependency Analysis | Understand dependencies between software components. |
| Change Impact Analysis | Identify directly and indirectly affected components. |
| Risk Assessment | Calculate a deterministic risk score and risk level. |
| Test Impact Analysis | Identify affected tests and explain their selection. |
| Regression Scope | Recommend an appropriate testing scope. |
| Architecture Analysis | Check architecture layering against defined rules. |
| Context Retrieval | Return prioritised repository context based on a query. |

### Example: Change Impact Analysis

Suppose an AI coding agent modifies:

`CustomerService.CalculateDiscount()`

ACE can help identify:

```text
Changed Component
    CustomerService.CalculateDiscount()
             |
             v
Affected Components
    OrderService
    CustomerController
    CheckoutService
             |
             v
Testing Considerations
    CustomerServiceTests
    OrderServiceTests
    CheckoutIntegrationTests
             |
             v
Risk Assessment
    Risk Level
    Risk Score
    Evidence Trail
```

The results provide the agent with additional context before it proceeds with further changes.

*Illustrative example of the intended analysis workflow.*

## Design Principles

**1. Engine First**

All intelligence resides in ACE Core. Different interfaces use the same underlying engine.

**2. Local First**

Repository index data is stored locally under `.ace`. Source code does not need to be sent to an external AI service for ACE analysis.

**3. Incremental Intelligence**

ACE indexes repositories on first use and updates the index incrementally.

**4. Evidence-Based Analysis**

Impact analysis provides relationships and evidence explaining why components are considered affected.

**5. AI Client Independence**

MCP provides an integration interface that can be used by compatible AI clients.

## Project Structure

```text
ace/
├── src/
│   ├── Ace.Core/
│   ├── Ace.Mcp.Server/
│   └── Ace.Cli/
│
├── tests/
│   ├── Ace.Core.Tests/
│   └── Ace.Mcp.Integration.Tests/
│
├── plugin/
│   └── qoder/
│
├── docs/
│   └── ACE_Plugin_User_Guide.md
│
├── Ace.sln
├── build.ps1
└── README.md
```

## Getting Started

### Requirements

- Windows x64 for the current packaged Qoder integration.
- PowerShell 7 for the build script.
- .NET SDK compatible with the solution.

### Build

Clone the repository:

```bash
git clone https://github.com/carso/ace.git
cd ace
```

Build the solution and run tests:

```powershell
pwsh ./build.ps1
```

To skip tests during packaging:

```powershell
pwsh ./build.ps1 -SkipTests
```

Alternatively, build and test directly:

```bash
dotnet build Ace.sln -c Release
dotnet test Ace.sln -c Release
```

### Qoder Integration

ACE currently provides a Qoder plugin package.

After building, locate:

```text
plugin/ace-qoder.zip
```

Install the package using Qoder's local plugin installation interface.

The plugin bundles the MCP server and launches it using stdio transport.

### Basic Workflow

Once installed:

1. Open a software repository in Qoder.
2. Ask the AI agent to analyse or explain the repository.
3. Make your code changes.
4. Run `/impact` to understand the potential impact.
5. Run `/regression` to identify the recommended testing scope.

Example:

```text
/impact src/Customer.Services/CustomerService.cs
```

```text
/regression --files src/Customer.Services/CustomerService.cs
```

For configuration, MCP tools, CLI commands and troubleshooting, see the [ACE Plugin User Guide](docs/ACE_Plugin_User_Guide.md).

## Technology

- C#
- .NET
- Model Context Protocol (MCP)
- Repository and code analysis
- Graph-based dependency intelligence
- Automated testing

## Project Status

ACE is under active development.

The current implementation includes the ACE Core engine, MCP server, CLI and Qoder integration.

The packaged Qoder integration currently targets Windows x64.

See the repository and documentation for the latest implementation details.

## Vision

Software engineering is evolving.

AI coding agents are becoming increasingly capable of writing and modifying code. However, the ability to understand an entire software system, reason about dependencies and assess the consequences of changes remains an important challenge.

ACE aims to bridge that gap.

**ACE — The Intelligence Layer Between AI Agents and Software Repositories.**

---

## Author

**Carso Leong**

Senior IT Professional | Solution Architecture | Technical Leadership | AI & Automation

GitHub: [@carso](https://github.com/carso)

LinkedIn: [Carso Leong](https://my.linkedin.com/in/carso-leong-9900905b)

## License

Apache License 2.0
