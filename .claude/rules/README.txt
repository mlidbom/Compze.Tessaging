# Rules folder

Project rules, read by both humans and the agent.

- `01-universal-shared` — always-on shared standards (a directory symlink into the `.claude-shared/` catalog)
- `02-compze-tessaging/` — always-on rules of this repository: building, testing and releasing, warnings
- `03-compze-library-design/` — always-on design rules of this repository's public libraries: copied from Compze's
  `02-universal-compze/01-strategy/` on 2026-12-24, under which these libraries were written, but for the names of the code
  policies' sproj and of the serializers, and this fproj's own since
- `path-scoped/` — rules that load only when touching matching files; `01-shared/` holds links into the catalog

Everything pulled from the `.claude-shared/` catalog (a git worktree of the machine's one clone of it, which the
SessionStart hook makes and keeps up to date) sits behind a `…-shared` entry. If `.claude-shared/` is missing, the next
session start makes it, or run `sh .claude/attach-shared-claude-config.sessionstart-hook.sh`. To sync with upstream, run
`sh .claude-shared/git-scripts/pull.sh` or `push.sh`.

(This README is `.txt` on purpose — a `README.md` with no frontmatter would inject into every session.)
