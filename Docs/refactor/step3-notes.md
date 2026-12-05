# Step 3 (module folders) — constraints collected before the move

Paper only. Add a line whenever a thread reports something a file move must respect.

- Tools compile game files by path: `Tools/PhysicsCheck/PhysicsCheck.csproj` and `Tools/TerrainCheck/TerrainCheck.csproj` include `../../Assets/Scripts/Physics/*.cs`. Any move must update these `Compile` paths in the same commit, and PhysicsCheck must still run identical.
- 2026-12-05 bugs thread (branch claude/project-thread-o9mnt3): new `Game/PlayerThrottle.cs` is pure C# (no UnityEngine) and is compiled by PhysicsCheck for the `tcoff` test. It must stay UnityEngine-free, and the PhysicsCheck `Compile` path to it must follow the move. Natural home: Core (or next to Physics), not a Unity-only module.
- 2026-12-05 bugs thread: new `Game/LiveMesh.cs` (empty marker component read by `GameManager.FreeWorldMeshCopies`). It must sit in a module that both GameManager and the world/racing-line code can see. Rule for any refactor: a mesh the game rewrites while racing needs the LiveMesh component, or FreeWorldMeshCopies freezes it.
- Never moved or renamed: anything under `Assets/Resources/` (loaded by path), `Assets/Editor/BuildScript.cs`, `Assets/Plugins/`.
