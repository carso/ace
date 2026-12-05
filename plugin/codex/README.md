# ACE plugin for Codex

Thin Codex adapter for the ACE MCP server. All intelligence lives in ACE Core;
this package only wires the bundled `Ace.Mcp.Server.exe` (stdio) into Codex and
provides skills that tell the agent when and how to use the ACE tools.

## Layout

```text
plugin/codex/
├── .codex-plugin/plugin.json   # Codex compatibility manifest
├── .mcp.json                   # bundled MCP server (dist/win-x64/Ace.Mcp.Server.exe)
├── skills/
│   ├── change-impact/          # implicit: before review/commit/merge
│   ├── repository-context/     # implicit: grounding in an unfamiliar repo
│   ├── ace-impact/             # explicit: $ace-impact (Qoder /impact equivalent)
│   └── ace-regression/         # explicit: $ace-regression (Qoder /regression equivalent)
└── dist/win-x64/               # staged by build.ps1 (self-contained server)
```

## Build

From the repository root:

```powershell
pwsh ./build.ps1
```

This builds, tests, publishes the win-x64 self-contained MCP server, stages it
into `plugin/codex/dist/win-x64/` and produces `plugin/ace-codex.zip`.

## Install

The repository ships a repo marketplace at `.agents/plugins/marketplace.json`
that exposes this plugin as `ace` under the `ace-local` source.

1. Build the plugin first (`build.ps1`) so `dist/win-x64/Ace.Mcp.Server.exe`
   exists inside `plugin/codex`.
2. In Codex CLI, run `/plugins`, choose the `ace-local` marketplace, and install
   **ACE - Agent Context Engine**. Alternatively register the marketplace once:

   ```bash
   codex plugin marketplace add /path/to/ace
   ```

3. Start a new Codex session so the bundled skills and MCP tools load.

To enable it per project, add to the repo's `.codex/config.toml`:

```toml
[plugins."ace@ace-local"]
enabled = true
```

### Manual fallback (any Codex version)

If your Codex build predates the plugin browser, register the MCP server
directly in `~/.codex/config.toml` (use the absolute path to the staged exe):

```toml
[mcp_servers.ace]
command = "C:/path/to/ace/plugin/codex/dist/win-x64/Ace.Mcp.Server.exe"
args = []
```

and copy the `skills/` folders into `~/.agents/skills/` (personal) or the
repo's `.agents/skills/` (repo-scoped).

## Usage

- Implicit: ask "what does this change affect?", "is this risky?", "which
  tests should I run?" or "give me an overview of this repo" — Codex matches
  the `change-impact` / `repository-context` skills.
- Explicit: `$ace-impact [files...] [--diff HEAD~1..HEAD]` or
  `$ace-regression [--files ...] [--diff ...]`.
- CLI equivalent (no Codex needed): `ace impact <path> ...` / `ace regression <path> ...`.

## Notes

- Windows x64 only for now: the bundled server is the win-x64 self-contained
  publish. The MCP protocol itself is transport-agnostic; other RIDs can be
  staged the same way once published.
- stdout of the server is reserved for MCP JSON-RPC framing; diagnostics go to
  stderr. Do not wrap the command in anything that writes to stdout.