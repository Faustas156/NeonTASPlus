# Claude Code Instructions

Read and strictly follow @AGENTS.md before proposing or making any code edits.
Read `ARCHITECTURE.md` on demand before planning, multi-file edits, or structural changes.

## Default Workflow
1. Non-trivial feature or multi-file change: run `/grill-me` first, then enter Plan Mode for plan review.
2. After edits: run `scripts\verify.bat` until exit `0`, then output the Change Receipt from `AGENTS.md`.
3. Never run `git reset --hard`, `git push --force`, or blind `git add -A`.
