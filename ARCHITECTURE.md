# Neon White AI — Architecture Map

> Structural map of where code lives and how data flows. Read on demand before planning or multi-file changes. Keep entries to 1 sentence per file.

## Entrypoints
- *(Populate once created, e.g., the Unity project folder and its main scene, or `src/<Name>.slnx` for plain .NET code)*

## Modules / Layers
| Path | Responsibility (1 sentence) | When to Open It |
| :--- | :--- | :--- |
| `scripts/verify.bat` | Builds and tests every `.sln`/`.slnx` in `src\`; skips cleanly when none exist. | Changing what the verify gate checks. |
| *(Add rows as real modules are created)* | | |

## Conventions
- Plain C# logic and its tests live under `src\` with their own solution file so `dotnet test` can run without the Unity editor.
- Unity projects keep their own generated root `.csproj`/`.sln` files (gitignored, never hand-edited).

## Data Flow Summary
1. *(Describe the main game/AI flow in 2–3 bullets once core modules exist)*
