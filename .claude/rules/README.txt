# Rules folder

Project rules, read by both humans and the agent.

- `01-universal-shared` — always-on shared standards (a directory symlink into the `.claude-shared/` catalog)
- `02-dbpool/` — always-on DbPool rules: what it is, building, testing and releasing, library design, the C# MCP bindings
- `path-scoped/` — rules that load only when touching matching files; `01-shared/` holds links into the catalog

**Start here:** [`path-scoped/01-shared/rules-folder.md`](path-scoped/01-shared/rules-folder.md) — how the folder is
loaded, the include order, and the `name.rationale.txt` rationale-sidecar convention.

Everything pulled from the `.claude-shared/` catalog (a git worktree of the machine's one clone of it, which the
SessionStart hook makes and keeps up to date) sits behind a `…-shared` entry, and shared skills are linked in
`.claude/skills/` with a `shared-` prefix. If `.claude-shared/` is missing, the next session start makes it, or run
`sh .claude/attach-shared-claude-config.sessionstart-hook.sh`. To sync with upstream, run
`sh .claude-shared/git-scripts/pull.sh` or `push.sh`.

(This README is `.txt` on purpose — a `README.md` with no frontmatter would inject into every session.)
