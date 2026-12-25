#!/bin/sh
# The structure lock: fails if the code's structure gets WORSE than Tools/Guards/structure.lock says. Adi, Dec 23:
# the Dec 5 tidy-up "got messed up again", so this time the build holds the line. What it holds (Docs/STRUCTURE.md):
#   - no new link between two feature folders (a folder starting to use another one it did not use)
#   - no new file over 1000 lines, and no bigger file growing past its locked size
#   - the hub classes (GameManager, MenuUI) get no more files, no more fields, no new users
#   - no more public changeable statics, no file outside the feature folders, no new top folder
#   - saved values go through Prefs (Core/Prefs.cs): no file that did not call PlayerPrefs may start to
# Getting better never fails. After an improvement: "sh Tools/Guards/structure_lock.sh --tighten" (it can only lower the
# numbers, and refuses while anything is worse). "--relock" loosens the lock: only with Adi's OK, and say why in the
# commit message. It reads the compiled code (Tools/CompileCheck, mode "structure"); the game is not touched.
here="$(cd "$(dirname "$0")" && pwd)"
out="$(cd "$here/../CompileCheck" && dotnet run -c Release -- structure ../../Assets/Scripts ../Guards/structure.lock "$@" 2>&1)"; rc=$?
printf '%s\n' "$out" | grep -v ': warning '
exit $rc
