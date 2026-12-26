# Tools/CompileCheck — compile the game scripts in seconds, and prove a refactor changes no compiled code

SyntaxCheck only parses: a wrong name, a missing `using` or a type error passes it and fails 15 minutes later in the
Unity cloud build. CompileCheck does a real C# compile of `Assets/Scripts` (everything Unity puts in Assembly-CSharp,
Editor folders left out) against Unity's API, for the Android and the WebGL defines, in about 15 seconds.

```bash
cd Tools/CompileCheck
dotnet run -c Release                                   # compile ../../Assets/Scripts: "compile OK" or the errors
dotnet run -c Release -- ildiff <before>/Assets/Scripts <after>/Assets/Scripts [dumpDir] [--moves] [--helpers <plan>]
dotnet run -c Release -- split ../../Assets/Scripts <plan file> [--dry]   # move members of a big type into partial files
dotnet run -c Release -- modules ../../Assets/Scripts   # which folder uses which, and the loops between them
dotnet run -c Release -- deps ../../Assets/Scripts      # the same per type (tab separated)
dotnet run -c Release -- structure ../../Assets/Scripts ../Guards/structure.lock   # the structure lock (use sh Tools/Guards/structure_lock.sh)
```
Then delete `bin/` and `obj/` (CLAUDE.md).

## structure: the structure lock
`sh Tools/Guards/structure_lock.sh` (in the cloud build). It reads the compiled code and the files, and fails when the
structure is worse than `Tools/Guards/structure.lock`: a new link between folders that goes up or sideways through the
layers, a new file over 1000 lines or a bigger one growing, a hub class (`GameManager`, `MenuUI`: a type with parts in
more than one folder) gaining files, fields or users, more public changeable statics, a script outside the feature
folders. `--tighten` rewrites the lock after an improvement and refuses while anything is worse; `--relock` rewrites it
whatever the state (only with Adi's OK). The rules: `Docs/STRUCTURE.md`.

## ildiff: the proof for a refactor
Compiles both trees and compares the compiled code (IL) of every type, field and method, with every reference
resolved by name. Two trees that differ only by moved files, moved classes or re-indented code print `IL IDENTICAL`.
Anything else is listed per type (`- before`, `+ after`). It also prints the order of the types that have a
`[RuntimeInitializeOnLoadMethod]` (Unity runs those in the order it finds them, which follows the file order).

What it normalises, because the C# compiler numbers some hidden names by position: lambdas, closures and iterator
state machines (`<>c__DisplayClass26_0`, `<Foo>b__26_0`, `<Foo>d__26`) are compared by the method they belong to,
not by that number. Everything else must match exactly, including the order of fields.

`--moves` (for a step that moves code between files): moving a method changes two things that are not its code, and
this mode leaves exactly those two out. (1) The source line the compiler passes to a `[CallerLineNumber]` parameter
(`WorldBuilder.LoadMark`: a line number in the loading log), and with it the byte size of that one instruction, so
instructions are named by their place in the method instead of their byte offset, and a short branch equals a long one.
(2) The order of the cached delegates in the compiler-made class `<>c`, which follows the order of the methods.
Everything else must still match exactly; a changed number or call still prints `IL DIFFERS`.

`--helpers <plan>` (for a step that moves helper methods and constant fields of one class into a static class of their
own, structure step 6a): the plan names the members, one per line, `GameManager::S -> HudDraw`. An instance method that
never used `this` becomes static, so every call of it loses the instruction that loaded the object. The BEFORE tree is
printed the way the AFTER tree must then look: the moved members under their new class, and at each call of a moved
method the load of the object left out. That load is found by following the evaluation stack back from the call, and it
must be a plain `this` or `this.<readonly field>` (a nested class that held the object); a call on anything else stops
the compare. The static initialisers of moved fields are lifted into the new class's initialiser. `maxstack` is not
compared (one slot less per call), nor the "init locals" flag of a body without locals.

It compares twice. **Without optimisation** the compiler keeps every local of the source and reorders nothing, so that
run must match exactly: it is the proof that both trees are the same program. **With optimisation** (what the game
ships) a method may still differ where a value that is used again can now stay on the evaluation stack (`dup`) because
no object is loaded in between; before, it went through a local (`stloc`, `ldloc`). Each such method is held to this:
with the loads and stores of locals and `dup` left out, every other instruction is the same in the same order, no
local was added, and the method did not grow. They are listed with their sizes. The last line is `IL IDENTICAL`, or
`IL IDENTICAL without optimisation; optimised code identical except N methods that got shorter`, or `IL DIFFERS`.
The optimised rule alone would not see two same-type locals swapped; the unoptimised run does, which is why both run.
A moved `readonly` field may also be read through its address (`ldsflda`, as in `HudGrey.r`); a write stops the compare.

**The feature kind** (structure step 6b: a feature of the hub class becomes a class of its own that the hub holds in
one field). Three more plan lines:
- `new GameManager::coach`: the hub's new field that holds the object. It must be set once, in the hub's
  constructor, by a plain `new` of a class whose constructor does nothing; the field and that `new` are left out.
- `GameManager::DrawCoachCard -> CoachCard (Paused, hudT)`: the method moves and is now handed these members of the
  hub, after its own parameters, in this order.
- `new CoachCard::SettingsChanged`: a method the new class did not have. It is printed, and accepted only where it
  replaces a statement it is exactly (see the third kind below).

Such a move cannot be `IL IDENTICAL`: the hub reaches the feature differently. The tool proves four things instead and
prints `IL IDENTICAL except where the hub reaches the feature (N methods, printed above)`, or `IL DIFFERS`:
1. A moved method is the same code with `this` now the new object: a read of `this.<given member>` is printed as a
   read of that argument, and any other use of the hub through `this` stops the compare. Both optimisation levels.
2. A method of the hub that differs is lined up with its old self; the lined-up part must match exactly (jumps and
   exception handlers included, both levels), and in the optimised code every changed part must be exactly one of:
   the same member reached through the holding field (one added `ldfld`); the same call, now handed the plan's members
   in the plan's order, with or without the method's own first test in front (same field of the feature, same
   constant, the opposite jump of the method's first test, which must return at once, and the jump must skip exactly
   the call); a call of a `new` method that is exactly the statement it replaces. Each is printed with its kind.
3. The holding field is only ever loaded as the object of one of the feature's own members (field or call): never
   handed on, stored, compared or tested.
4. A member handed over by value is the value the old code read in place. A field: nothing that can run before one of
   its reads in the old method writes it; the tool follows the calls made before those reads through the whole game
   and stops on what it cannot follow (a delegate, `ldftn`, a virtual call in the game, a method without a body).
   A property: its getter writes nothing and calls nothing outside the game but plain reads; nothing that runs before
   its read writes what it reads; it is the first thing the method reads (after its first test, when that test stands
   in front of the call), so it is worked out on the same occasions as before. One property per method.
Taken as given, not proven: static constructors set only their own class's fields, and Unity's and .NET's own code
does not write the game's fields. The planted changes this kind was tested with: `Docs/refactor/step6b-planted-changes.py`.
A plan without the three lines goes through the same code as before; both earlier proofs and their planted changes
were re-run with this version.

## split: move members of a big type into partial files
`split <Scripts dir> <plan>` moves the named members (methods, nested types, properties with bodies; with `type *`
whole top-level types) out of a file into new files of the same `partial` type, text for text, with their comments.
It refuses fields, constants, auto properties and constructors (their order in the type follows the file order, and the
order of static initialisers with it), anything next to or inside `#if` / `#region`, a name that is not there, and a
target file that already exists; on any problem nothing is written. The plan names members, not lines, so it can be run
again on a newer version of the file. Then prove it: `ildiff <before> <after> --moves` must print `IL IDENTICAL`.
Plans: `Docs/refactor/step2-*.plan`.

Known, explained differences for moves (see Docs/refactor/):
- A `partial` class split over files in different folders (GameManager has 24 parts): the compiler orders its fields
  and field initialisers by file order, so `.ctor` / `.cctor` show the same initialisers in another order.
  `python3 Tools/CompileCheck/init_order_check.py <dumpDir> GameManager` checks that no initialiser reads a field
  another one sets (then the order cannot matter).

## Limits
- Unity's API comes from the `UnityEngine.Modules` 2021.3 reference package (nuget.org), plus the few Unity 6 members
  the game uses, added in `UnityRefs.cs`. If the game starts using another Unity 6-only API, this tool reports an
  error the cloud build does not have: add the member to `UnityRefs.cs`. The cloud build stays the final word.
- It does not compile shaders, and it does not run anything.
