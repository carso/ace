# ACE plugin for Claude Code

Thin Claude Code adapter for the ACE MCP server. All intelligence lives in ACE
Core; this package only wires the bundled `Ace.Mcp.Server.exe` (stdio) into
Claude Code and provides commands and skills that tell the agent when and how
to use the ACE tools.

## Layout

```text
plugin/claude/
├── .claude-plugin/plugin.json  # plugin manifest
├── .mcp.json                   # bundled MCP server (${CLAUDE_PLUGIN_ROOT}/dist/win-x64/...)
├── commands/
│   ├── impact.md               # /ace:impact  (Qoder /impact equivalent)
│   └── regression.md           # /ace:regression (Qoder /regression equivalent)
├── skills/
│   ├── change-impact/          # implicit: before review/commit/merge
│   └── repository-context/     # implicit: grounding in an unfamiliar repo
└── dist/win-x64/               # staged by build.ps1 (self-contained server)
```

## Build

From the repository root:

```powershell
pwsh ./build.ps1
```

This builds, tests, publishes the win-x64 self-contained MCP server, stages it
into `plugin/claude/dist/win-x64/` and produces `plugin/ace-claude.zip`.

## Install

The repository ships a marketplace catalog at `.claude-plugin/marketplace.json`
(`ace-local`) that exposes this plugin.

```text
# inside a Claude Code session
/plugin marketplace add /path/to/ace          # local checkout (build first)
/plugin marketplace add carso/ace             # or from GitHub
/plugin install ace@ace-local
```

Restart the session (or reload plugins) afterwards. Verify with `/plugin` and
`/mcp` — the `ace` server and its tools should appear.

For development without a marketplace, load the folder directly:

```bash
claude --plugin-dir /path/to/ace/plugin/claude
```

### Manual fallback (standalone MCP, no plugin)

Register the server with the Claude Code CLI (absolute path to the staged exe):

```bash
claude mcp add ace -- C:/path/to/ace/plugin/claude/dist/win-x64/Ace.Mcp.Server.exe
```

Then copy `skills/` into `~/.claude/skills/` and `commands/*.md` into
`~/.claude/commands/` if you want the guidance and slash commands too.

## Usage

- Implicit: ask "what does this change affect?", "is this risky?", "which
  tests should I run?" or "give me an overview of this repo" — the bundled
  skills steer Claude to the ACE tools.
- Explicit: `/ace:impact [files...] [--diff HEAD~1..HEAD]` or
  `/ace:regression [--files ...] [--diff ...]`.
- CLI equivalent (no Claude Code needed): `ace impact <path> ...` /
  `ace regression <path> ...`.

## Notes

- Windows x64 only for now: the bundled server is the win-x64 self-contained
  publish. `${CLAUDE_PLUGIN_ROOT}` keeps the path portable across install
  locations; other RIDs can be staged the same way once published.
- stdout of the server is reserved for MCP JSON-RPC framing; diagnostics go to
  stderr. Do not wrap the command in anything that writes to stdout.
- An enabled plugin runs its MCP server in every session; disable it with
  `/plugin` or `claude plugin disable ace` when not needed.