# Project Agent Rules (`AGENTS.md`)

All AI coding agents working in this repository must follow these rules. Read `ARCHITECTURE.md` on demand before planning, multi-file edits, or structural changes.

Stack: C# with Unity and .NET. This folder may hold a new project or, later, work on an existing codebase. When existing code is present, map these rules to its real layout instead of renaming folders.

## Architectural & Anti-Slop Invariants
- **Core Logic vs. Unity/Side Effects:** Keep game and AI logic in plain C# classes (no `MonoBehaviour`, no `UnityEngine` dependency where avoidable) so it can be built and unit-tested with `dotnet test`. `MonoBehaviour`s are thin adapters: they read input, call core logic, and apply results to the scene. Pass explicit typed data (structs/records/classes) across boundaries, not loose dictionaries.
- **External Integrations Behind Adapters:** Isolate file I/O, network calls, AI/ML APIs, and OS-specific calls behind small interfaces with clear error handling.
- **Unity Hygiene:** Never hand-edit Unity-generated `.csproj`/`.sln` files at the Unity project root or anything in `Library/`, `Temp/`, `Obj/`. Keep `.meta` files with their assets (move/rename assets inside the Unity editor or move the `.meta` too). Avoid per-frame allocations and `GetComponent`/`Find` calls inside `Update` loops; cache references.
- **Safe Persistence & Crash Visibility:** Write important save/config files atomically (write to a temp file, then rename). Never swallow exceptions (`catch {}` / `catch (Exception) { }`); log with context (`Debug.LogException` in Unity code, a logger or rethrow in core code).
- **Secrets & Local State Separation:** Keep `.env` files, API keys, and personal local data in gitignored paths. Never hardcode personal machine paths (`C:\Users\name\...`).
- **Dependency Restraint:** Prefer the .NET base library, Unity built-ins, and packages already in the project. Never add a NuGet or Unity package without explaining what problem it solves, why existing tools aren't enough, and getting approval first.
- **Cohesion Over Bloat:** Keep files focused (soft ceiling ~400–600 lines), split only along real responsibility boundaries, avoid speculative abstraction layers where a plain method works, and avoid circular references between assemblies.

## Verification Integrity Rules (Zero Shortcut-Cheating)
- **Single Verify Gate:** Run `scripts\verify.bat` after edits. Never claim "done" or "tests pass" without running it and observing exit code `0`. It builds and tests the plain .NET solution(s) in `src\`; Unity editor tests are not part of it, so for Unity-side changes also state what you checked in the editor (or what I should check).
- **Never Weaken Tests to Pass:** Never delete, skip (`[Ignore]`, `Skip =`), or loosen an existing assertion just to turn a red check green, and never mock away the actual unit under test.
- **No Silent Suppressions:** Never add `#pragma warning disable`, `[SuppressMessage]`, or `!` null-forgiving operators to hide a problem without a 1-line comment explaining why it is unavoidable.

## Explanation & Working Style (Intermediate–Experienced)
- **Skip Syntax 101:** I can read code and follow roughly what it does. Don't explain basic C# syntax, loops, or Git basics.
- **Unpack New Patterns & Decisions:** When you introduce a new class, design pattern, unfamiliar Unity/.NET API, or non-obvious structure, briefly explain (1) what role it plays, (2) what gets messy or breaks without it, and (3) why it beat a simpler option.
- Highlight non-obvious tradeoffs, invariants, failure modes, and Unity-specific gotchas (serialization, execution order, lifecycle, main-thread-only APIs).
- Give exact copy-paste commands + expected output for manual environment/config steps.
- In `Concepts / Code Unpacked`, proactively unpack any new pattern, library call, or structural tradeoff introduced in this edit in 2–4 plain sentences.

## Change Receipt, Map Sync & Bailout Rules
1. **Change Receipt (After Code Edits):**
   - *Fast path:* For trivial tweaks (<15 lines in 1 file, no behavior/schema change), give a 2–3 line summary + verify exit status.
   - *Standard edit:* End with:
     1. **What Changed for You:** 1–2 sentences on gameplay/runtime behavior first.
     2. **Files Touched:** `| File Path | ~Lines (+/-) | Reason (1 sentence) |`
     3. **Concepts / Code Unpacked:** Matched to my Explanation & Working Style above.
     4. **Scope Sanity Check:** Required if >4 files or >200 net lines changed. Justify why it wasn't smaller.
     5. **How to Test With Your Own Eyes:** 2–3 concrete manual checks (e.g., in the Unity editor) beyond the verify script.
2. **Keep `ARCHITECTURE.md` Alive:** Whenever a file/folder is added, renamed, moved, or deleted, update `ARCHITECTURE.md` (1 sentence per file) in the same task.
3. **Two-Strike Doom-Loop Bailout:** If fixing the same error fails twice in a row, STOP editing. Paste the 3–5 relevant error lines, explain the suspected cause, and offer a targeted rollback (`git restore -- <path>`, never blind `git reset --hard`) or a fresh chat.
4. **Stop When It Works:** Implement strictly what was approved. No drive-by refactors. Suggest a fresh chat when switching to an unrelated goal or when context grows long.

## Git
- Stage files explicitly (`git add -- <files>`), never blind `git add -A`. Never `git reset --hard` or `git push --force`.
- Commit only when I ask.
