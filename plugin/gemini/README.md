# ACE extension for Gemini CLI

Thin Gemini CLI adapter for the ACE MCP server. All intelligence lives in ACE
Core; this package only wires the bundled `Ace.Mcp.Server.exe` (stdio) into
Gemini CLI and provides context, skills and commands that tell the agent when
and how to use the ACE tools.

## Layout

```text
plugin/gemini/
├── gemini-extension.json       # extension manifest (MCP server + context file)
├── GEMINI.md                   # always-loaded context: when/how to use ACE tools
├── commands/
│   ├── impact.toml             # /impact  (Qoder /impact equivalent)
│   └── regression.toml         # /regression (Qoder /regression equivalent)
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
into `plugin/gemini/dist/win-x64/` and produces `plugin/ace-gemini.zip`.

## Install

Gemini CLI copies the extension into `~/.gemini/extensions/` on install.

```bash
# from a local checkout (build first so dist/win-x64 exists)
gemini extensions install /path/to/ace/plugin/gemini

# or from GitHub (requires the staged server to be committed or released)
gemini extensions install https://github.com/carso/ace --ref main
```

For development, link instead of copy so changes apply immediately:

```bash
gemini extensions link /path/to/ace/plugin/gemini
```

Restart the CLI session after installing. Verify with `/extensions list` and
`/mcp` (the `ace` server and its tools should appear).

### Manual fallback (any Gemini CLI version)

If your Gemini CLI build predates extensions, register the MCP server directly
in `~/.gemini/settings.json` (absolute path to the staged exe):

```json
{
  "mcpServers": {
    "ace": {
      "command": "C:/path/to/ace/plugin/gemini/dist/win-x64/Ace.Mcp.Server.exe",
      "args": []
    }
  }
}
```

Then merge `GEMINI.md` into your project's `GEMINI.md` and copy `commands/*.toml`
into `~/.gemini/commands/` (global) or `<project>/.gemini/commands/` (project).

## Usage

- Implicit: ask "what does this change affect?", "is this risky?", "which
  tests should I run?" or "give me an overview of this repo" — the GEMINI.md
  context and bundled skills steer Gemini to the ACE tools.
- Explicit: `/impact [files...] [--diff HEAD~1..HEAD]` or
  `/regression [--files ...] [--diff ...]`.
- CLI equivalent (no Gemini needed): `ace impact <path> ...` / `ace regression <path> ...`.

## Notes

- Windows x64 only for now: the bundled server is the win-x64 self-contained
  publish. The manifest uses `${extensionPath}` / `${/}` so the path resolves
  portably once other RIDs are staged.
- stdout of the server is reserved for MCP JSON-RPC framing; diagnostics go to
  stderr. Do not wrap the command in anything that writes to stdout.
- If a user/project `settings.json` defines an MCP server also named `ace`,
  that definition takes precedence over this extension's.