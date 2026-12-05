// LiveMesh.cs — a marker for a mesh that is rewritten while the game runs (the racing line, ...). Once a world is
// built, GameManager.FreeWorldMeshCopies drops the CPU copy of every mesh under it to save RAM; a mesh rewritten
// after that can no longer be written (Unity logs "Not allowed to access vertices" every frame and draws nothing).
// That is how the racing line disappeared from Dec 1 (commit 4cf60b1) to Dec 5. Put this on the GameObject of any
// mesh under the world that changes after load, and FreeWorldMeshCopies keeps it readable. No Update: no cost.
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LiveMesh : MonoBehaviour { }
