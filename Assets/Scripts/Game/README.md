# Assets/Scripts/Game

Since Dec 6 2026 the scripts live in feature folders next to this one (Core, Race, Career, Car, People, World, Rendering,
Cinematics, UI, Sound, Diagnostics); `Docs/CODEMAP.md` lists every file.

This folder stays on purpose: a branch started before the move that adds a new script lands it here when it is
rebased (without this file, git would guess a new home for it and stop the rebase with a "file location" conflict).
When you next touch such a file, move it to its feature folder with `git mv` (nothing else changes: every folder
builds into the same assembly).
