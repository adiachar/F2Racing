// CompileCheck — compiles the game scripts outside Unity, in seconds (see README.md).
//   dotnet run -c Release                                   full compile of ../../Assets/Scripts (Android and WebGL defines)
//   dotnet run -c Release -- compile <Scripts dir>
//   dotnet run -c Release -- asm <Scripts dir> <folder> [name]   can the folder be an assembly of its own (structure step 7)
//   dotnet run -c Release -- ildiff <before Scripts> <after Scripts> [dumpDir] [--moves] [--helpers <plan>]   compiled code of two trees, method by method
//                                                           (--moves: for a step that moves code between files, see "Move mode" below;
//                                                            --helpers: for a step that moves helper methods into a static class, see "Helper mode")
//   dotnet run -c Release -- deps <Scripts dir>             which type uses which (tab separated)
//   dotnet run -c Release -- modules <Scripts dir>          the same per folder of Assets/Scripts, with the loops in it
//   dotnet run -c Release -- structure <Scripts dir> [lock] [--tighten | --relock]   the structure lock (Tools/Guards/structure_lock.sh, Docs/STRUCTURE.md)
//   dotnet run -c Release -- split <Scripts dir> <plan file> [--dry]   move members of a big type into partial files (Docs/refactor/step2-split.md)
// Files are compiled in ordinal path order (as Unity lists them); Editor folders are left out (they build in their own assembly).
using System.Text;
using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.CSharp;
using Mono.Cecil; using Mono.Cecil.Cil;

if (args.Length == 0) args = new[] { "compile", "../../Assets/Scripts" };
string mode = args[0];
string refDir = UnityRefs.Dir();
var Resolver = new DefaultAssemblyResolver();
Resolver.AddSearchDirectory(Path.GetDirectoryName(typeof(object).Assembly.Location));
Resolver.AddSearchDirectory(refDir);
string[][] defineSets = {
    new[] { "UNITY_ANDROID", "UNITY_5_3_OR_NEWER", "UNITY_2021_3_OR_NEWER", "UNITY_6000_0_OR_NEWER", "ENABLE_IL2CPP" },
    new[] { "UNITY_WEBGL", "UNITY_5_3_OR_NEWER", "UNITY_2021_3_OR_NEWER", "UNITY_6000_0_OR_NEWER", "ENABLE_IL2CPP" } };
string[] setNames = { "Android", "WebGL" };

List<MetadataReference> Refs(string _)
{
    var refs = new List<MetadataReference>();
    foreach (var d in Directory.GetFiles(refDir, "*.dll")) refs.Add(MetadataReference.CreateFromFile(d));
    foreach (var d in Directory.GetFiles(Path.GetDirectoryName(typeof(object).Assembly.Location), "*.dll"))
        try { refs.Add(MetadataReference.CreateFromFile(d)); } catch { }
    return refs;
}

// one or more assemblies: asm map = name -> (dirs, deps). Default: one Assembly-CSharp of everything.
// Release is what the game ships (Unity compiles player scripts with optimisations on). ildiff --helpers also compares at
// Debug, where the compiler keeps every local of the source and reorders nothing.
OptimizationLevel Opt = OptimizationLevel.Release;
(byte[] dll, List<Diagnostic> errs, CSharpCompilation comp) Compile(string dir, string[] defines, List<MetadataReference> refs, IEnumerable<string> files = null, string name = "Assembly-CSharp")
{
    var po = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: defines);
    files ??= Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor/"));
    var ts = files.OrderBy(f => f, StringComparer.Ordinal).Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, Path.GetRelativePath(dir, f))).ToList();
    var c = CSharpCompilation.Create(name, ts, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, deterministic: true, optimizationLevel: Opt));
    var ms = new MemoryStream();
    var r = c.Emit(ms);
    return (r.Success ? ms.ToArray() : null, r.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList(), c);
}

// Roslyn numbers lambdas / closures / iterators by the index of their method in the containing type's member list
// (e.g. <>c__DisplayClass26_0, <Foo>b__26_0, <>9__26_0, <Foo>g__Bar|26_0, <Foo>d__26). Removing or moving a member shifts
// these numbers without changing any code, so they are replaced by the member's own signature before comparing.
Dictionary<string, string[]> Ordinals(CSharpCompilation c)
{
    var map = new Dictionary<string, string[]>();
    void Walk(INamespaceOrTypeSymbol ns)
    {
        foreach (var m in ns.GetMembers())
        {
            if (m is INamespaceSymbol n) Walk(n);
            else if (m is INamedTypeSymbol t)
            {
                map[CecilName(t)] = t.GetMembers().Select(x => x.Kind + " " + x.ToDisplayString()).ToArray();
                Walk(t);
            }
        }
    }
    Walk(c.Assembly.GlobalNamespace);
    return map;
}
string CecilName(INamedTypeSymbol t) => t.ContainingType != null ? CecilName(t.ContainingType) + "/" + t.MetadataName
    : (t.ContainingNamespace.IsGlobalNamespace ? "" : t.ContainingNamespace.ToDisplayString() + ".") + t.MetadataName;
Dictionary<string, string[]> Ord = null;
var GenRx = new System.Text.RegularExpressions.Regex(@"^(<[^>]*>)(?:(c__DisplayClass|9__|b__|g__[^|]*\|)(\d+)(_\d+.*)|(d__)(\d+))$");
string NormName(string name, TypeReference owner)
{
    var mt = GenRx.Match(name);
    if (!mt.Success || Ord == null) return name;
    var t = owner; while (t != null && t.Name.StartsWith("<")) t = t.DeclaringType;
    if (t == null) return name;
    bool sm = mt.Groups[5].Success;
    int ord = int.Parse(sm ? mt.Groups[6].Value : mt.Groups[3].Value);
    string key = t.FullName;
    string mem = Ord.TryGetValue(key, out var ms) && ord < ms.Length ? ms[ord] : "?" + ord;
    return mt.Groups[1].Value + (sm ? "d__" : mt.Groups[2].Value) + "{" + mem + "}" + (sm ? "" : mt.Groups[4].Value);
}
string NT(TypeReference t)
{
    switch (t)
    {
        case null: return "";
        case GenericInstanceType g: return NT(g.ElementType) + "<" + string.Join(",", g.GenericArguments.Select(NT)) + ">";
        case ArrayType a: return NT(a.ElementType) + "[" + new string(',', a.Rank - 1) + "]";
        case ByReferenceType r: return NT(r.ElementType) + "&";
        case PointerType p: return NT(p.ElementType) + "*";
        case GenericParameter gp: return gp.FullName;
        case RequiredModifierType rq: return NT(rq.ElementType) + " modreq(" + NT(rq.ModifierType) + ")";
        case OptionalModifierType oq: return NT(oq.ElementType) + " modopt(" + NT(oq.ModifierType) + ")";
    }
    if (t.DeclaringType != null) return NT(t.DeclaringType) + "/" + NormName(t.Name, t.DeclaringType);
    return t.FullName;
}
string NM(MethodReference m)
{
    string gen = m is GenericInstanceMethod gim ? "<" + string.Join(",", gim.GenericArguments.Select(NT)) + ">" : "";
    var el = m is GenericInstanceMethod g2 ? g2.ElementMethod : m;
    return NT(el.ReturnType) + " " + (MovedTo(m.DeclaringType, m.Name) ?? NT(m.DeclaringType)) + "::" + NormName(m.Name, m.DeclaringType) + gen + "(" + string.Join(",", el.Parameters.Select(p => NT(p.ParameterType))) + ")";
}
string NF(FieldReference f) => NT(f.FieldType) + " " + (MovedTo(f.DeclaringType, f.Name) ?? NT(f.DeclaringType)) + "::" + NormName(f.Name, f.DeclaringType);
// Helper mode (ildiff ... --helpers <plan>), for a step that moves helper methods and constant fields of one class into
// another class, where an instance method that never used "this" becomes static (structure step 6a: GameManager's HUD
// helpers into HudDraw). The plan names the members: "GameManager::S -> HudDraw". The BEFORE tree is then printed the
// way the AFTER tree must look if nothing else changed:
//   - a moved member prints under its new class, as internal (and static);
//   - at every call of a moved instance method, the instructions that loaded the object it was called on are left out
//     (found by following the evaluation stack, so it is the load that belonged to THAT call). They must be a plain
//     "this", or "this.<field>" of a nested class that held the object; anything else fails;
//   - inside a moved instance method "this" must not be used, and the arguments are named by their place in the list;
//   - the static initialisers of the moved fields leave the old class's .cctor and make the new class's .cctor.
// Everything else must still match exactly. maxstack (the compiler's own count of stack slots) is not compared, since a
// call that no longer loads the object needs one slot less; the "init locals" flag is not compared for a body without
// locals (it does nothing there, and a body that shrinks under 64 bytes gets a header that has no such flag).
// The compare runs twice. Without optimisation the compiler keeps every local of the source and reorders nothing: that
// run must match exactly, and it is the proof that the two trees are the same program. With optimisation (what ships) a
// few methods may differ, because a value used again can now stay on the evaluation stack where the loaded object was
// in the way before; those are held to the rule in TempsOnly (below, in the driver) and listed.
Dictionary<string, string> HelperPlan = null; bool HelperBefore = false; int HelperThis = 0, HelperThrough = 0, HelperCalls = 0;
List<string> HelperNotes = new List<string>();
// Feature mode (the same --helpers plan, structure step 6b): a feature of the hub class becomes a class of its own that
// the hub HOLDS. Its instance fields and methods stay instance members, now of the new class. Extra plan lines:
//   new GameManager::coach                                  the hub's new field that holds the object (made in its constructor)
//   GameManager::DrawCoachCard -> CoachCard (Paused, hudT)  the method now gets these members of the hub as arguments,
//                                                           after its own parameters and under the same names
// A moved method's body must be the same code where "this" is now the new object: a read of this.hudT or this.Paused
// becomes a read of that argument, and any other use of the hub through "this" stops the compare. What the hub's own
// methods do differently (they reach the feature through the holding field, pass the arguments, test before a call)
// cannot be the same code: those places are found as hunks. In the optimised code each hunk must be exactly one of
// three kinds (StrictHunk); the holding field may only be the object of the feature's own members; and a member given
// by value must be proven unchanged up to where the old code read it (Effects, CanReach). README: "The feature kind".
Dictionary<string, string[]> HelperArgs = new Dictionary<string, string[]>();
HashSet<string> HelperNew = new HashSet<string>();
// a new static method without parameters that returns nothing (AFTER side): its instructions, by its signature. A
// statement of the hub may become a call of it only if the method IS that statement (see StrictHunk)
Dictionary<string, List<string>> HelperNewBody = new Dictionary<string, List<string>>();
Dictionary<string, (bool isStatic, Mono.Cecil.MethodAttributes access)> HelperAfterM = new Dictionary<string, (bool, Mono.Cecil.MethodAttributes)>();
Dictionary<string, Mono.Cecil.FieldAttributes> HelperAfterF = new Dictionary<string, Mono.Cecil.FieldAttributes>();
string MovedTo(TypeReference owner, string name)
{
    if (HelperPlan == null || !HelperBefore || owner == null) return null;
    if (HelperPlan.TryGetValue(owner.FullName + "::" + name, out var to)) return to;
    if ((name.StartsWith("get_") || name.StartsWith("set_")) && HelperPlan.TryGetValue(owner.FullName + "::" + name.Substring(4), out to)) return to; // a moved property's accessors
    return null;
}
// a constructor that does nothing but call Object's (the unoptimised build puts a "nop" after that call)
bool TrivialCtor(MethodDefinition m)
{
    if (m == null || m.Name != ".ctor" || !m.HasBody || m.Parameters.Count != 0 || m.Body.HasExceptionHandlers) return false;
    var l = m.Body.Instructions.Where(i => i.OpCode.Code != Code.Nop).ToList();
    return l.Count == 3 && l[0].OpCode.Code == Code.Ldarg_0 && l[1].OpCode.Code == Code.Call
        && ((MethodReference)l[1].Operand).FullName == "System.Void System.Object::.ctor()" && l[2].OpCode.Code == Code.Ret;
}
int Pops(Instruction ins, MethodDefinition m, int depth)
{
    switch (ins.OpCode.Code)
    {
        case Code.Call: case Code.Callvirt: { var mr = (MethodReference)ins.Operand; return mr.Parameters.Count + (mr.HasThis && !mr.ExplicitThis ? 1 : 0); }
        case Code.Newobj: return ((MethodReference)ins.Operand).Parameters.Count;
        case Code.Calli: { var cs = (CallSite)ins.Operand; return cs.Parameters.Count + 1 + (cs.HasThis && !cs.ExplicitThis ? 1 : 0); }
        case Code.Ret: return m.ReturnType.FullName == "System.Void" ? 0 : 1;
    }
    switch (ins.OpCode.StackBehaviourPop)
    {
        case StackBehaviour.Pop0: return 0;
        case StackBehaviour.Pop1: case StackBehaviour.Popi: case StackBehaviour.Popref: return 1;
        case StackBehaviour.Pop1_pop1: case StackBehaviour.Popi_pop1: case StackBehaviour.Popi_popi: case StackBehaviour.Popi_popi8: case StackBehaviour.Popi_popr4:
        case StackBehaviour.Popi_popr8: case StackBehaviour.Popref_pop1: case StackBehaviour.Popref_popi: return 2;
        case StackBehaviour.Popi_popi_popi: case StackBehaviour.Popref_popi_popi: case StackBehaviour.Popref_popi_popi8: case StackBehaviour.Popref_popi_popr4:
        case StackBehaviour.Popref_popi_popr8: case StackBehaviour.Popref_popi_popref: return 3;
        case StackBehaviour.PopAll: return depth;
    }
    throw new Exception("stack: pop of " + ins.OpCode.Name);
}
int Pushes(Instruction ins)
{
    switch (ins.OpCode.Code)
    {
        case Code.Call: case Code.Callvirt: return ((MethodReference)ins.Operand).ReturnType.FullName == "System.Void" ? 0 : 1;
        case Code.Calli: return ((CallSite)ins.Operand).ReturnType.FullName == "System.Void" ? 0 : 1;
        case Code.Newobj: return 1;
    }
    switch (ins.OpCode.StackBehaviourPush)
    {
        case StackBehaviour.Push0: return 0;
        case StackBehaviour.Push1: case StackBehaviour.Pushi: case StackBehaviour.Pushi8: case StackBehaviour.Pushr4: case StackBehaviour.Pushr8: case StackBehaviour.Pushref: return 1;
        case StackBehaviour.Push1_push1: return 2;
    }
    throw new Exception("stack: push of " + ins.OpCode.Name);
}
// the depth of the evaluation stack before every instruction (the same on every path that reaches it: the CLI's rule)
Dictionary<Instruction, int> Depths(MethodDefinition m)
{
    var d = new Dictionary<Instruction, int>(); var work = new Stack<(Instruction, int)>();
    void Reach(Instruction i, int depth)
    {
        if (i == null) return;
        if (d.TryGetValue(i, out int old)) { if (old != depth) throw new Exception("stack: two depths at @" + i.Offset + " in " + m.FullName); return; }
        d[i] = depth; work.Push((i, depth));
    }
    Reach(m.Body.Instructions[0], 0);
    foreach (var h in m.Body.ExceptionHandlers)
    {
        Reach(h.TryStart, 0);
        Reach(h.HandlerStart, h.HandlerType == ExceptionHandlerType.Catch || h.HandlerType == ExceptionHandlerType.Filter ? 1 : 0);
        if (h.FilterStart != null) Reach(h.FilterStart, 1);
    }
    while (work.Count > 0)
    {
        var (i, depth) = work.Pop();
        int after = depth - Pops(i, m, depth) + Pushes(i);
        if (after < 0) throw new Exception("stack: below zero at @" + i.Offset + " in " + m.FullName);
        switch (i.OpCode.FlowControl)
        {
            case FlowControl.Branch: Reach((Instruction)i.Operand, i.OpCode.Code == Code.Leave || i.OpCode.Code == Code.Leave_S ? 0 : after); break;
            case FlowControl.Cond_Branch:
                if (i.Operand is Instruction[] sw) foreach (var t in sw) Reach(t, after); else Reach((Instruction)i.Operand, after);
                Reach(i.Next, after); break;
            case FlowControl.Return: case FlowControl.Throw: break;
            default: Reach(i.Next, after); break;
        }
    }
    return d;
}
// the instructions that computed the value sitting "below" places under the top of the stack just before "at"
// (below = 0: the value on top): from the instruction that pushed it to the last one that still touched it
List<Instruction> Producer(MethodDefinition m, Dictionary<Instruction, int> d, Instruction at, int below)
{
    int p = d[at] - 1 - below;   // the slot the value sits in
    var list = m.Body.Instructions; int c = list.IndexOf(at), i = c - 1;
    while (i >= 0 && !(d.TryGetValue(list[i], out int di) && di == p)) i--;
    if (i < 0) throw new Exception("stack: no producer for @" + at.Offset + " in " + m.FullName);
    int e = i;
    for (int t = i; t < c; t++) if (d.TryGetValue(list[t], out int dt) && dt - Pops(list[t], m, dt) <= p) e = t;
    return list.Skip(i).Take(e - i + 1).ToList();
}
// Feature mode: what a set of instructions, and everything they call inside the game, can write and read. Used for a
// member of the hub that a moved method is now GIVEN (its value at the call) where it used to READ it in place: the two
// are the same only if nothing that can run before such a read changes the member. Fields are told apart by name; a
// write through an array, a pointer or a reference is one flag, a read through one another. Anything that cannot be
// followed (a delegate, a virtual call inside the game, a method without a body) is reported and stops the compare.
// "strict" is for a getter that is given by value: there even a call out of the game must be a plain read (a getter, an
// operator, maths). Not followed: static constructors (taken to set only their own class's fields).
void Effects(IEnumerable<Instruction> code, ModuleDefinition mod, Fx fx, bool strict, HashSet<string> seen)
{
    foreach (var ins in code)
    {
        if (fx.unknown != null) return;
        var c = ins.OpCode.Code; string on = ins.OpCode.Name;
        if (ins.Operand is FieldReference fr)
        {
            string fn = fr.DeclaringType.GetElementType().FullName + "::" + fr.Name;
            if (c == Code.Stfld || c == Code.Stsfld) fx.W.Add(fn);
            else if (c == Code.Ldflda || c == Code.Ldsflda) { fx.W.Add(fn); fx.R.Add(fn); }
            else fx.R.Add(fn);
            continue;
        }
        if (on.StartsWith("stelem") || on.StartsWith("stind") || c == Code.Stobj || c == Code.Cpobj || c == Code.Initobj || c == Code.Cpblk || c == Code.Initblk) { fx.wRef = true; continue; }
        if (on.StartsWith("ldelem") || on.StartsWith("ldind") || c == Code.Ldobj) { fx.rRef = true; continue; }
        if (c == Code.Calli || c == Code.Ldftn || c == Code.Ldvirtftn) { fx.unknown = on + " " + Op(ins.Operand); return; }
        if (!(ins.Operand is MethodReference mr) || !(c == Code.Call || c == Code.Callvirt || c == Code.Newobj)) continue;
        if (!(mr.DeclaringType.GetElementType().Scope is ModuleDefinition))
        {
            // outside the game (Unity, .NET): it cannot write the game's fields. A delegate's Invoke can run anything
            string dn = mr.DeclaringType.GetElementType().FullName;
            if (mr.Name == "Invoke") { fx.unknown = "a delegate is called: " + mr.FullName; return; }
            if (strict && !(mr.Name.StartsWith("get_") || mr.Name.StartsWith("op_") || dn == "UnityEngine.Mathf" || dn == "System.Math" || dn == "System.MathF")) { fx.unknown = "a call out of the game that is not a plain read: " + mr.FullName; return; }
            continue;
        }
        MethodDefinition md = null; try { md = mr.Resolve(); } catch { }
        if (md == null || !md.HasBody) { fx.unknown = "a method without a body: " + mr.FullName; return; }
        if (md.DeclaringType.IsInterface || (md.IsVirtual && !md.IsFinal && !md.DeclaringType.IsSealed)) { fx.unknown = "a virtual call inside the game: " + mr.FullName; return; }
        if (!seen.Add(md.FullName)) continue;
        if (seen.Count > 4000) { fx.unknown = "more than 4000 methods are reached"; return; }
        Effects(md.Body.Instructions, mod, fx, strict, seen);
    }
}
// the instructions of a body from which one of "targets" can still be reached (the targets themselves left out)
HashSet<Instruction> CanReach(MethodDefinition m, IEnumerable<Instruction> targets)
{
    var pred = new Dictionary<Instruction, List<Instruction>>();
    void Edge(Instruction a, Instruction b) { if (a == null || b == null) return; if (!pred.TryGetValue(b, out var l)) pred[b] = l = new List<Instruction>(); l.Add(a); }
    foreach (var i in m.Body.Instructions)
    {
        var fc = i.OpCode.FlowControl;
        if (i.Operand is Instruction t) Edge(i, t);
        if (i.Operand is Instruction[] ts) foreach (var x in ts) Edge(i, x);
        if (fc != FlowControl.Branch && fc != FlowControl.Return && fc != FlowControl.Throw) Edge(i, i.Next);
    }
    foreach (var h in m.Body.ExceptionHandlers) // anything inside a try can end up in its handler
        for (var i = h.TryStart; i != null && i != h.TryEnd; i = i.Next) { Edge(i, h.HandlerStart); if (h.FilterStart != null) Edge(i, h.FilterStart); }
    var res = new HashSet<Instruction>(); var work = new Stack<Instruction>(targets);
    while (work.Count > 0) { var x = work.Pop(); if (pred.TryGetValue(x, out var l)) foreach (var y in l) if (res.Add(y)) work.Push(y); }
    foreach (var x in targets) res.Remove(x);
    return res;
}
// Move mode (ildiff ... --moves), for a step that moves code between files. Moving a method changes two things that are not
// its code: (1) the source line the compiler passes to a [CallerLineNumber] parameter (WorldBuilder.LoadMark, a line in the
// loading log), and with a smaller or bigger number the byte size of that instruction, so every offset after it; (2) the
// order of the cached delegates in the compiler-made class "<>c", which follows the order of the methods. In move mode an
// instruction is named by its place in the method, a short branch is the same as a long one, a [CallerLineNumber] constant
// reads "<caller line>", and the fields of "<>c" are compared as a set. Everything else must still match exactly.
bool Moves = false; int CallerLines = 0;
Dictionary<Instruction, int> InsIndex = null;
bool IsCallerLine(Instruction ins)
{
    if (ins.Next == null || !(ins.Next.OpCode.Code == Code.Call || ins.Next.OpCode.Code == Code.Callvirt) || !ins.OpCode.Name.StartsWith("ldc.i4")) return false;
    MethodDefinition md = null; try { md = (ins.Next.Operand as MethodReference)?.Resolve(); } catch { }
    if (md == null || md.Parameters.Count == 0) return false;
    return md.Parameters[md.Parameters.Count - 1].CustomAttributes.Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.CallerLineNumberAttribute");
}
string Op(object o)
{
    switch (o)
    {
        case null: return "";
        case Instruction i: return "@" + (InsIndex != null ? InsIndex[i] : i.Offset);
        case Instruction[] ia: return "[" + string.Join(",", ia.Select(x => "@" + (InsIndex != null ? InsIndex[x] : x.Offset))) + "]";
        case MethodReference mr: return NM(mr);
        case FieldReference fr: return NF(fr);
        case TypeReference tr: return NT(tr);
        case string s: return "\"" + s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\"", "\\\"") + "\"";
        case VariableDefinition v: return "V" + v.Index;
        case ParameterDefinition p: return "A" + p.Index;
        case float f: return f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        case double d: return d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        default: return Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
    }
}
string CA(Mono.Collections.Generic.Collection<CustomAttribute> cas) => cas.Count == 0 ? "" :
    " [" + string.Join("; ", cas.Select(a => NT(a.AttributeType) + "(" + string.Join(",", a.ConstructorArguments.Select(x => Op(x.Value))) + ")" +
        string.Join("", a.Fields.Select(f => " " + f.Name + "=" + Op(f.Argument.Value))) + string.Join("", a.Properties.Select(f => " " + f.Name + "=" + Op(f.Argument.Value))))) + "]";

// canonical text per type (offsets kept: same IL gives same offsets)
SortedDictionary<string, string> Dump(byte[] dll, List<string> typeOrder, Dictionary<string, string[]> ord, SortedDictionary<string, string> afterDump = null)
{
    Ord = ord;
    bool helper = HelperPlan != null; HelperBefore = helper && afterDump != null;
    var movedFields = new Dictionary<string, List<string>>(); var movedMethods = new Dictionary<string, List<(string n, string text)>>(); var movedProps = new Dictionary<string, List<string>>();
    var dests = helper ? new HashSet<string>(HelperPlan.Values) : new HashSet<string>();
    var movedInit = new Dictionary<string, List<Instruction>>(); string cctorHead = null;
    var res = new SortedDictionary<string, string>(StringComparer.Ordinal);
    var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(dll), new ReaderParameters { AssemblyResolver = Resolver });
    IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> ts) => ts.SelectMany(t => new[] { t }.Concat(All(t.NestedTypes)));
    foreach (var t in All(asm.MainModule.Types))
    {
        string tn = NT(t);
        typeOrder?.Add(tn);
        var sb = new StringBuilder();
        sb.Append("type ").Append(tn).Append(' ').Append(t.Attributes).Append(" : ").Append(NT(t.BaseType))
          .Append(" {").Append(string.Join(",", t.Interfaces.Select(i => NT(i.InterfaceType)))).Append('}').Append(CA(t.CustomAttributes)).Append('\n');
        foreach (var f in Moves && t.Name == "<>c" ? t.Fields.OrderBy(f => NormName(f.Name, t), StringComparer.Ordinal) : (IEnumerable<FieldDefinition>)t.Fields) // declaration order kept: it is the field layout
        {
            string fto = MovedTo(t, f.Name); var fa = f.Attributes;
            if (helper && !HelperBefore && dests.Contains(tn)) HelperAfterF[tn + "::" + f.Name] = fa & Mono.Cecil.FieldAttributes.FieldAccessMask;
            if (helper && !HelperBefore && HelperNew.Contains(t.FullName + "::" + f.Name))
            {
                if (f.IsStatic || !dests.Contains(NT(f.FieldType))) throw new Exception("helper mode: the new field " + f.FullName + " must be an instance field of a class the plan moves members to");
                HelperNotes.Add("new field " + NT(f.FieldType) + " " + t.FullName + "::" + f.Name + " (" + (fa & Mono.Cecil.FieldAttributes.FieldAccessMask) + (f.IsInitOnly ? ", readonly" : "") + "), left out of the comparison");
                continue;
            }
            if (fto != null) // the access (private, internal) is the new class's own business: it is taken from the AFTER tree
                fa = (fa & ~Mono.Cecil.FieldAttributes.FieldAccessMask) | (HelperAfterF.TryGetValue(fto + "::" + f.Name, out var afa) ? afa : Mono.Cecil.FieldAttributes.Assembly);
            string ft = "  field " + NT(f.FieldType) + ' ' + NormName(f.Name, t) + ' ' + fa
              + (f.HasConstant ? " = " + Op(f.Constant) : "") + (f.InitialValue is { Length: > 0 } iv ? " init " + Convert.ToBase64String(iv) : "") + CA(f.CustomAttributes) + '\n';
            if (fto != null) { if (!movedFields.ContainsKey(fto)) movedFields[fto] = new List<string>(); movedFields[fto].Add(ft); } else sb.Append(ft);
        }
        foreach (var p in t.Properties.OrderBy(p => NT(p.PropertyType) + " " + p.Name, StringComparer.Ordinal))
        {
            string pt = "  prop " + NT(p.PropertyType) + " " + p.Name + CA(p.CustomAttributes) + '\n';
            if (MovedTo(t, p.Name) is string pto) { if (!movedProps.ContainsKey(pto)) movedProps[pto] = new List<string>(); movedProps[pto].Add(pt); } else sb.Append(pt);
        }
        foreach (var e in t.Events.OrderBy(p => p.FullName, StringComparer.Ordinal)) sb.Append("  event ").Append(e.FullName).Append('\n');
        var sbType = sb;
        foreach (var m in t.Methods.Select(m => (m, n: NM(m))).OrderBy(x => x.n, StringComparer.Ordinal).Select(x => x.m))
        {
            string mto = MovedTo(t, m.Name); var ma = m.Attributes;
            if (helper && !HelperBefore && dests.Contains(tn) && t.Methods.Count(x => x.Name == m.Name) == 1) HelperAfterM[tn + "::" + m.Name] = (m.IsStatic, ma & Mono.Cecil.MethodAttributes.MemberAccessMask);
            if (helper && !HelperBefore && HelperNew.Contains(t.FullName + "::" + m.Name))
            {
                // feature mode: a method the new class did not have before (the plan names it). It cannot be compared: it is printed to be read
                HelperNotes.Add("new method, left out of the comparison: " + NM(m) + " " + (ma & Mono.Cecil.MethodAttributes.MemberAccessMask) + (m.IsStatic ? ", static" : "") + " { " + (m.HasBody ? string.Join("; ", m.Body.Instructions.Select(x => (x.OpCode.Name + " " + Op(x.Operand)).Trim())) : "") + " }");
                if (m.IsStatic && m.HasBody && m.Parameters.Count == 0 && m.ReturnType.FullName == "System.Void" && m.Body.Variables.Count == 0 && !m.Body.HasExceptionHandlers && !m.HasGenericParameters
                    && m.Body.Instructions.All(x => !(x.Operand is Instruction) && !(x.Operand is Instruction[])))
                    HelperNewBody[NM(m)] = m.Body.Instructions.Where(x => x.OpCode.Code != Code.Nop).Select(x => (x.OpCode.Name + " " + Op(x.Operand)).Trim()).ToList();
                continue;
            }
            if (helper && dests.Contains(tn) && TrivialCtor(m)) { if (!HelperBefore) HelperNotes.Add("new class " + tn + ": its empty constructor is left out of the comparison"); continue; }
            (bool isStatic, Mono.Cecil.MethodAttributes access) am = default; bool haveAm = mto != null && HelperAfterM.TryGetValue(mto + "::" + m.Name, out am);
            bool stays = mto != null && !m.IsStatic && haveAm && !am.isStatic;   // an instance method of the new object (feature mode)
            bool wasInstance = mto != null && !m.IsStatic && !stays;            // an instance method that becomes static (it never used "this")
            string[] passed = stays && HelperArgs.TryGetValue(t.FullName + "::" + m.Name, out var pa0) ? pa0 : Array.Empty<string>();
            string head = NM(m);
            if (mto != null)
            {
                if (t.Methods.Count(x => x.Name == m.Name) != 1 || m.IsVirtual || m.HasGenericParameters) throw new Exception("helper mode: a moved method must be one plain method of its name: " + m.FullName);
                ma = (ma & ~Mono.Cecil.MethodAttributes.MemberAccessMask) | (haveAm ? am.access : Mono.Cecil.MethodAttributes.Assembly);
                if (!stays) ma |= Mono.Cecil.MethodAttributes.Static;
                if (passed.Length > 0)
                {
                    // the hub's members it is now given: their types join the parameter list, in the plan's order
                    var types = passed.Select(n => t.Fields.FirstOrDefault(f => f.Name == n && !f.IsStatic)?.FieldType ?? t.Properties.FirstOrDefault(q => q.Name == n && q.GetMethod != null && !q.GetMethod.IsStatic)?.PropertyType
                        ?? throw new Exception("helper mode: " + t.FullName + " has no instance field or property " + n + " to pass to " + m.Name)).Select(NT);
                    head = head.Substring(0, head.Length - 1) + (m.Parameters.Count > 0 ? "," : "") + string.Join(",", types) + ")";
                }
                HelperNotes.Add((stays ? "instance, moved    " : wasInstance ? "instance -> static " : "static, moved      ") + head + (passed.Length > 0 ? "   given: " + string.Join(", ", passed) : ""));
            }
            else if (HelperArgs.ContainsKey(t.FullName + "::" + m.Name)) throw new Exception("helper mode: the plan passes members to " + m.FullName + ", which does not move");
            sb = mto != null ? new StringBuilder() : sbType;
            sb.Append("  method ").Append(head).Append(' ').Append(ma).Append(' ').Append(m.ImplAttributes).Append(CA(m.CustomAttributes));
            foreach (var p in m.Parameters) if (p.HasConstant || p.HasCustomAttributes) sb.Append(" p" + p.Index + (p.HasConstant ? "=" + Op(p.Constant) : "") + CA(p.CustomAttributes));
            sb.Append('\n');
            if (!m.HasBody) { if (mto != null) throw new Exception("helper mode: no body: " + m.FullName); continue; }
            var b = m.Body;
            sb.Append(helper ? "    init " : "    maxstack " + b.MaxStackSize + " init ").Append(helper && b.Variables.Count == 0 && !b.Instructions.Any(x => x.OpCode.Code == Code.Localloc) ? "-" : b.InitLocals.ToString()).Append(" locals ").Append(string.Join(",", b.Variables.Select(v => NT(v.VariableType)))).Append('\n');
            // helper mode, BEFORE side: what this body no longer does once the helpers have moved
            var skip = new HashSet<Instruction>(); var callNow = new HashSet<Instruction>(); var argNow = new Dictionary<Instruction, int>();
            if (HelperBefore)
            {
                Dictionary<Instruction, int> dep = null; var thisUsed = new HashSet<Instruction>();
                bool IsThis(List<Instruction> r) => r.Count == 1 && r[0].OpCode.Code == Code.Ldarg_0 && m.HasThis;
                foreach (var ins in b.Instructions)
                {
                    if (ins.Operand is MethodReference mr && MovedTo(mr.DeclaringType, mr.Name) is string cto)
                    {
                        if (ins.OpCode.Code != Code.Call && ins.OpCode.Code != Code.Callvirt) throw new Exception("helper mode: a moved method is used other than by a call (" + ins.OpCode.Name + ") in " + m.FullName);
                        HelperCalls++;
                        if (!mr.HasThis) continue;
                        dep ??= Depths(m);
                        var recv = Producer(m, dep, ins, mr.Parameters.Count);
                        if (HelperAfterM.TryGetValue(cto + "::" + mr.Name, out var cam) && !cam.isStatic)
                        {
                            // the method called is an instance method of the new object. From another moved method of that object
                            // the call stays as it is; from the hub it now goes through the holding field: a hunk, checked later
                            if (stays && cto == mto && IsThis(recv))
                            {
                                if (HelperArgs.ContainsKey(mr.DeclaringType.FullName + "::" + mr.Name)) throw new Exception("helper mode: " + m.FullName + " calls " + mr.Name + ", which is given members of the hub: not supported");
                                thisUsed.Add(recv[0]); callNow.Add(ins);
                            }
                            continue;
                        }
                        bool isThis = IsThis(recv);
                        bool through = recv.Count == 2 && recv[0].OpCode.Code == Code.Ldarg_0 && m.HasThis && recv[1].OpCode.Code == Code.Ldfld
                            && ((FieldReference)recv[1].Operand).FieldType.FullName == mr.DeclaringType.FullName && ((FieldReference)recv[1].Operand).Resolve().IsInitOnly;
                        if (!isThis && !through) throw new Exception("helper mode: " + NM(mr) + " is called on something that is not this or a readonly field of this, in " + m.FullName + ": " + string.Join(" ; ", recv.Select(x => x.OpCode.Name + " " + Op(x.Operand))));
                        if (recv.Any(x => skip.Contains(x))) throw new Exception("helper mode: one load serves two calls in " + m.FullName);
                        foreach (var x in recv) skip.Add(x);
                        callNow.Add(ins); thisUsed.Add(recv[0]);
                        if (isThis) HelperThis++; else { HelperThrough++; HelperNotes.Add("called through " + NF((FieldReference)recv[1].Operand) + " (its null check is gone): " + NM(mr) + " in " + NM(m)); }
                    }
                    else if (ins.OpCode.Code == Code.Stsfld && ins.Operand is FieldReference fr && MovedTo(fr.DeclaringType, fr.Name) is string dest && m.Name == ".cctor" && m.DeclaringType.FullName == fr.DeclaringType.FullName)
                    {
                        // a moved static field's initialiser: out of the old class's static constructor, into the new class's
                        dep ??= Depths(m);
                        var val = Producer(m, dep, ins, 0); val.Add(ins);
                        if (val.Any(x => x.Operand is Instruction || x.Operand is VariableDefinition || x.OpCode.Name.StartsWith("ldloc") || x.OpCode.Name.StartsWith("stloc") || x.OpCode.Name.StartsWith("ldarg")))
                            throw new Exception("helper mode: the initialiser of " + NF(fr) + " is not a plain constant expression");
                        foreach (var x in val) skip.Add(x);
                        if (!movedInit.ContainsKey(dest)) movedInit[dest] = new List<Instruction>();
                        movedInit[dest].AddRange(val);
                        cctorHead = "  method System.Void {0}::.cctor() " + m.Attributes + ' ' + m.ImplAttributes + '\n';
                    }
                    else if (ins.Operand is FieldReference fr2 && MovedTo(fr2.DeclaringType, fr2.Name) != null)
                    {
                        var fd = fr2.Resolve();
                        if (fd.IsStatic && fd.IsInitOnly && ins.OpCode.Code != Code.Ldsfld && ins.OpCode.Code != Code.Ldsflda)
                            throw new Exception("helper mode: a moved readonly field is used other than by a read (" + ins.OpCode.Name + ") in " + m.FullName); // ldsflda: the compiler's way to read one member of a readonly struct (HudGrey.r); what follows it is compared as everything else
                        if (!fd.IsStatic && m.IsConstructor && !m.IsStatic && m.DeclaringType.FullName == fr2.DeclaringType.FullName && ins.OpCode.Code == Code.Stfld && !stays)
                        {
                            dep ??= Depths(m);
                            if (IsThis(Producer(m, dep, ins, 1))) throw new Exception("helper mode: the moved instance field " + fr2.Name + " has an initialiser (in " + m.FullName + "): not supported");
                        }
                    }
                }
                if (stays)
                {
                    // feature mode: inside a method of the new object, "this" may only be what moved with it. A read of a member the
                    // plan passes becomes a read of that argument; anything else of the hub stops the compare
                    dep ??= Depths(m);
                    foreach (var ins in b.Instructions)
                    {
                        if (ins.Operand is FieldReference fr && (ins.OpCode.Code == Code.Ldfld || ins.OpCode.Code == Code.Ldflda || ins.OpCode.Code == Code.Stfld))
                        {
                            var recv = Producer(m, dep, ins, ins.OpCode.Code == Code.Stfld ? 1 : 0);
                            if (!IsThis(recv)) continue;
                            if (MovedTo(fr.DeclaringType, fr.Name) == mto) { thisUsed.Add(recv[0]); continue; }
                            int k = fr.DeclaringType.FullName == t.FullName ? Array.IndexOf(passed, fr.Name) : -1;
                            if (k < 0) throw new Exception("helper mode: " + m.FullName + " uses " + fr.FullName + ", which neither moves with it nor is passed to it");
                            if (ins.OpCode.Code != Code.Ldfld) throw new Exception("helper mode: " + m.FullName + " writes or takes the address of " + fr.Name + ", which is passed to it by value");
                            skip.Add(recv[0]); thisUsed.Add(recv[0]); argNow[ins] = m.Parameters.Count + k;
                        }
                        else if (ins.Operand is MethodReference mr2 && mr2.HasThis && (ins.OpCode.Code == Code.Call || ins.OpCode.Code == Code.Callvirt))
                        {
                            var recv = Producer(m, dep, ins, mr2.Parameters.Count);
                            if (!IsThis(recv) || thisUsed.Contains(recv[0])) continue;
                            int k = mr2.DeclaringType.FullName == t.FullName && mr2.Name.StartsWith("get_") && mr2.Parameters.Count == 0 ? Array.IndexOf(passed, mr2.Name.Substring(4)) : -1;
                            if (k < 0) throw new Exception("helper mode: " + m.FullName + " calls " + mr2.FullName + " on this, which neither moves with it nor is passed to it");
                            skip.Add(recv[0]); thisUsed.Add(recv[0]); argNow[ins] = m.Parameters.Count + k;
                        }
                    }
                    foreach (var ins in b.Instructions)
                        if ((ins.OpCode.Code == Code.Ldarg_0 || (ins.Operand is ParameterDefinition pd0 && pd0.Index < 0)) && !thisUsed.Contains(ins))
                            throw new Exception("helper mode: " + m.FullName + " uses this for something other than a member that moves with it (@" + ins.Offset + ")");
                    if (passed.Length > 0)
                    {
                        // given by value at the call, read in place before: the same only if nothing that can run before a
                        // read changes the member (and, for a property, if its getter writes nothing)
                        var reads = argNow.Keys.ToList();
                        var pre = CanReach(m, reads);
                        var fxPre = new Fx(); Effects(b.Instructions.Where(pre.Contains), m.Module, fxPre, false, new HashSet<string>());
                        if (fxPre.unknown != null) throw new Exception("helper mode: " + m.FullName + " is given " + string.Join(", ", passed) + " by value, but before it reads them it does something that cannot be followed: " + fxPre.unknown);
                        foreach (var pn in passed)
                        {
                            string key = t.FullName + "::" + pn;
                            var getter = t.Properties.FirstOrDefault(q => q.Name == pn)?.GetMethod;
                            if (getter == null)
                            {
                                if (fxPre.W.Contains(key)) throw new Exception("helper mode: " + m.FullName + " is given " + pn + " by value, but " + pn + " can be written before it is read there");
                                HelperNotes.Add("given by value: " + pn + " to " + m.Name + " (a field; nothing that can run before its " + reads.Count(x => x.Operand is FieldReference f0 && f0.Name == pn) + " read(s) writes it)");
                                continue;
                            }
                            var fxG = new Fx(); var seenG = new HashSet<string>(); Effects(getter.Body.Instructions, m.Module, fxG, true, seenG);
                            if (fxG.unknown != null) throw new Exception("helper mode: " + m.FullName + " is given the property " + pn + " by value, but its getter does something that cannot be followed: " + fxG.unknown);
                            if (fxG.W.Count > 0 || fxG.wRef) throw new Exception("helper mode: " + m.FullName + " is given the property " + pn + " by value, but its getter writes (" + string.Join(", ", fxG.W.Take(3)) + (fxG.wRef ? " through a reference" : "") + ")");
                            var hit = fxG.R.FirstOrDefault(fxPre.W.Contains);
                            if (hit != null || (fxG.rRef && fxPre.wRef)) throw new Exception("helper mode: " + m.FullName + " is given the property " + pn + " by value, but what its getter reads (" + (hit ?? "an array or a reference") + ") can be written before it is read there");
                            HelperNotes.Add("given by value: " + pn + " to " + m.Name + " (a property; its getter writes nothing, " + (seenG.Count + 1) + " method(s) followed, and nothing that can run before its " + reads.Count(x => x.Operand is MethodReference g0 && g0.Name == "get_" + pn) + " read(s) writes what it reads)");
                        }
                    }
                }
            }
            else if (helper && HelperNew.Count > 0 && m.IsConstructor && !m.IsStatic)
            {
                // feature mode, AFTER side: the hub's constructor makes the new object and keeps it. Exactly that is left out
                Dictionary<Instruction, int> dep = null;
                foreach (var ins in b.Instructions)
                    if (ins.OpCode.Code == Code.Stfld && ins.Operand is FieldReference fr && HelperNew.Contains(fr.DeclaringType.FullName + "::" + fr.Name))
                    {
                        dep ??= Depths(m);
                        var recv = Producer(m, dep, ins, 1); var val = Producer(m, dep, ins, 0);
                        if (!(recv.Count == 1 && recv[0].OpCode.Code == Code.Ldarg_0) || !(val.Count == 1 && val[0].OpCode.Code == Code.Newobj && ((MethodReference)val[0].Operand).Parameters.Count == 0 && TrivialCtor(((MethodReference)val[0].Operand).Resolve())))
                            throw new Exception("helper mode: the new field " + fr.FullName + " is not set by a plain \"new\" of a class with an empty constructor, in " + m.FullName);
                        skip.Add(recv[0]); skip.Add(val[0]); skip.Add(ins);
                        HelperNotes.Add("new: " + m.DeclaringType.FullName + "'s constructor sets " + fr.Name + " = new " + NT(fr.FieldType) + "(), left out of the comparison");
                    }
            }
            if (helper && !HelperBefore && HelperNew.Count > 0)
            {
                // feature mode, AFTER side: the object the hub holds is used for nothing but its own members (a field of it read
                // or written, a method of it called). It is never handed on, kept elsewhere, compared or tested: so the field
                // that holds it is the only way to it, and nothing outside the hub and the feature can change the feature
                Dictionary<Instruction, int> dep = null; HashSet<Instruction> asRecv = null;
                foreach (var ins in b.Instructions)
                {
                    if (!(ins.Operand is FieldReference hf) || !HelperNew.Contains(hf.DeclaringType.FullName + "::" + hf.Name) || skip.Contains(ins)) continue;
                    if (ins.OpCode.Code != Code.Ldfld) throw new Exception("helper mode: " + m.FullName + " does something else than load the held object " + hf.Name + " (" + ins.OpCode.Name + ")");
                    if (asRecv == null)
                    {
                        dep = Depths(m); asRecv = new HashSet<Instruction>();
                        foreach (var x in b.Instructions)
                        {
                            int below = -1; TypeReference owner = null;
                            if (x.Operand is FieldReference xf && (x.OpCode.Code == Code.Ldfld || x.OpCode.Code == Code.Ldflda || x.OpCode.Code == Code.Stfld)) { below = x.OpCode.Code == Code.Stfld ? 1 : 0; owner = xf.DeclaringType; }
                            else if (x.Operand is MethodReference xm && xm.HasThis && (x.OpCode.Code == Code.Call || x.OpCode.Code == Code.Callvirt)) { below = xm.Parameters.Count; owner = xm.DeclaringType; }
                            if (below < 0 || !dests.Contains(NT(owner))) continue;
                            var r = Producer(m, dep, x, below);
                            if (r.Count == 2 && r[0].OpCode.Code == Code.Ldarg_0 && m.HasThis && r[1].OpCode.Code == Code.Ldfld && r[1].Operand is FieldReference rf && NT(rf.FieldType) == NT(owner)) asRecv.Add(r[1]);
                        }
                    }
                    if (!asRecv.Contains(ins)) throw new Exception("helper mode: " + m.FullName + " uses the held object " + hf.Name + " for something other than a member of its own (@" + ins.Offset + ")");
                }
            }
            if (Moves || helper)
            {
                // an instruction is named by its place among the ones that stay; a jump to one that is left out lands on the next that stays
                InsIndex = new Dictionary<Instruction, int>(); int n = 0;
                foreach (var ins in b.Instructions) if (!skip.Contains(ins)) InsIndex[ins] = n++;
                for (int q = b.Instructions.Count - 1, next = n; q >= 0; q--) { var ins = b.Instructions[q]; if (skip.Contains(ins)) InsIndex[ins] = next; else next = InsIndex[ins]; }
            }
            foreach (var ins in b.Instructions)
            {
                if (skip.Contains(ins)) continue;
                if (Moves && IsCallerLine(ins)) { CallerLines++; sb.Append("    @").Append(InsIndex[ins]).Append(" ldc.i4 <caller line>\n"); continue; }
                string opn = (Moves || helper) && ins.OpCode.OperandType == OperandType.ShortInlineBrTarget ? ins.OpCode.Name.Substring(0, ins.OpCode.Name.Length - 2) : ins.OpCode.Name;
                string opd = Op(ins.Operand);
                if (helper)
                {
                    // arguments by their place in the parameter list, so an instance method and its static twin read the same
                    int slot = ins.OpCode.Code switch { Code.Ldarg_0 => 0, Code.Ldarg_1 => 1, Code.Ldarg_2 => 2, Code.Ldarg_3 => 3, _ => -1 };
                    if (slot >= 0) { opn = "ldarg"; opd = m.HasThis ? (slot == 0 ? "this" : "A" + (slot - 1)) : "A" + slot; }
                    else if (ins.Operand is ParameterDefinition pd) { opn = opn.EndsWith(".s") ? opn.Substring(0, opn.Length - 2) : opn; opd = pd.Index < 0 ? "this" : "A" + pd.Index; }
                    if (wasInstance && opd == "this") throw new Exception("helper mode: " + m.FullName + " uses this, it cannot become static");
                    if (callNow.Contains(ins)) opn = "call";
                    if (argNow.TryGetValue(ins, out int ak)) { opn = "ldarg"; opd = "A" + ak; }
                }
                sb.Append("    @").Append(Moves || helper ? InsIndex[ins] : ins.Offset).Append(' ').Append(opn).Append(' ').Append(opd).Append('\n');
            }
            foreach (var h in b.ExceptionHandlers) sb.Append("    eh ").Append(h.HandlerType).Append(' ').Append(Op(h.TryStart)).Append(' ').Append(Op(h.TryEnd)).Append(' ').Append(Op(h.HandlerStart)).Append(' ').Append(Op(h.HandlerEnd)).Append(' ').Append(Op(h.FilterStart)).Append(' ').Append(NT(h.CatchType)).Append('\n');
            if (mto != null) { if (!movedMethods.ContainsKey(mto)) movedMethods[mto] = new List<(string, string)>(); movedMethods[mto].Add((NM(m), sb.ToString())); sb = sbType; }
        }
        res[tn] = sbType.ToString();
    }
    // helper mode, BEFORE side: the classes the moved members now make up. A class that is new holds only them. A class the
    // BEFORE tree already has (a second move into it) keeps its own members: the moved fields come after its own, and
    // their initialisers after its own in its static constructor, which is where the AFTER tree must declare them.
    foreach (var dest in movedFields.Keys.Concat(movedMethods.Keys).Concat(movedInit.Keys).Concat(movedProps.Keys).Distinct().ToList())
    {
        var head = new List<string>(); var ms = new List<(string n, string text)>();
        if (res.TryGetValue(dest, out var have))
        {
            StringBuilder cur = null; string curN = null;
            foreach (var l in have.Split('\n'))
            {
                if (l.StartsWith("  method ")) { if (cur != null) ms.Add((curN, cur.ToString())); cur = new StringBuilder(); var tk = l.Substring(9).Split(' '); curN = tk[0] + " " + tk[1]; }
                if (cur != null) { if (l.Length > 0) cur.Append(l).Append('\n'); } else if (l.Length > 0) head.Add(l + "\n");
            }
            if (cur != null) ms.Add((curN, cur.ToString()));
        }
        else head.Add(afterDump.TryGetValue(dest, out var at) ? at.Substring(0, at.IndexOf('\n') + 1) : "type " + dest + " (not in the AFTER tree)\n");
        if (movedFields.TryGetValue(dest, out var fs)) { int at2 = head.FindLastIndex(l => l.StartsWith("  field ")); head.InsertRange(at2 < 0 ? 1 : at2 + 1, fs); }
        if (movedProps.TryGetValue(dest, out var ps))
        {
            var all = head.Where(l => l.StartsWith("  prop ")).Concat(ps).OrderBy(l => l, StringComparer.Ordinal).ToList();
            int at3 = head.FindIndex(l => l.StartsWith("  prop ")); if (at3 < 0) at3 = head.FindLastIndex(l => l.StartsWith("  field ")) + 1; if (at3 <= 0) at3 = 1;
            head.RemoveAll(l => l.StartsWith("  prop ")); head.InsertRange(Math.Min(at3, head.Count), all);
        }
        if (movedMethods.TryGetValue(dest, out var mm)) ms.AddRange(mm);
        if (movedInit.TryGetValue(dest, out var init))
        {
            string cn = "System.Void " + dest + "::.cctor()"; int ci = ms.FindIndex(x => x.n == cn);
            var cl = ci >= 0 ? ms[ci].text.Split('\n').Where(l => l.Length > 0).ToList() : new List<string> { string.Format(cctorHead, dest).TrimEnd('\n'), "    init - locals ", "    @0 ret " };
            if (!cl[cl.Count - 1].TrimEnd().EndsWith(" ret") || cl.Any(l => l.StartsWith("    eh "))) throw new Exception("helper mode: the static constructor of " + dest + " does not end in a plain ret");
            int n = cl.Count(l => l.StartsWith("    @")) - 1; // the place of its ret
            if (cl.Take(cl.Count - 1).Any(l => (" " + l + " ").Contains(" @" + n + " ") && !l.StartsWith("    @" + n + " "))) throw new Exception("helper mode: a jump to the end of the static constructor of " + dest);
            cl.RemoveAt(cl.Count - 1);
            foreach (var ins in init) cl.Add("    @" + n++ + " " + ins.OpCode.Name + " " + Op(ins.Operand));
            cl.Add("    @" + n + " ret ");
            if (ci >= 0) ms.RemoveAt(ci);
            ms.Add((cn, string.Concat(cl.Select(l => l + "\n"))));
        }
        var sb = new StringBuilder(string.Concat(head));
        foreach (var x in ms.OrderBy(x => x.n, StringComparer.Ordinal)) sb.Append(x.text);
        if (!res.ContainsKey(dest)) typeOrder?.Add(dest);
        res[dest] = sb.ToString();
    }
    HelperBefore = false;
    return res;
}

if (mode == "compile")
{
    var refs = Refs(refDir); int bad = 0;
    for (int k = 0; k < defineSets.Length; k++)
    {
        var (dll, errs, _) = Compile(args[1], defineSets[k], refs);
        Console.WriteLine(setNames[k] + ": " + (errs.Count == 0 ? "compile OK (" + dll.Length + " bytes)" : errs.Count + " errors"));
        foreach (var e in errs.Take(40)) Console.WriteLine("  " + e);
        bad += errs.Count;
    }
    return bad == 0 ? 0 : 1;
}
if (mode == "asm")
{
    // Can a folder be an assembly of its own (an .asmdef, structure step 7)? Compiles <folder> alone, then the rest of
    // the game against it, as Unity would: the folder may use nothing of the rest, and the rest only its public parts.
    // args: asm <Scripts dir> <folder> [assembly name]
    var refs = Refs(refDir); int bad = 0; string root = args[1], folder = args[2].TrimEnd('/'), an = args.Length > 3 ? args[3] : "Game." + folder;
    var all = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor/")).ToList();
    bool In(string f) => Path.GetRelativePath(root, f).Replace('\\', '/').StartsWith(folder + "/");
    for (int k = 0; k < defineSets.Length; k++)
    {
        var (lib, e1, _) = Compile(root, defineSets[k], refs, all.Where(In), an);
        Console.WriteLine(setNames[k] + " " + an + ": " + (e1.Count == 0 ? "compiles alone (" + lib.Length + " bytes)" : e1.Count + " errors"));
        foreach (var e in e1.Take(20)) Console.WriteLine("  " + e);
        bad += e1.Count; if (lib == null) continue;
        var refs2 = new List<MetadataReference>(refs) { MetadataReference.CreateFromImage(lib) };
        var (rest, e2, _) = Compile(root, defineSets[k], refs2, all.Where(f => !In(f)));
        Console.WriteLine(setNames[k] + " the rest against it: " + (e2.Count == 0 ? "compile OK (" + rest.Length + " bytes)" : e2.Count + " errors"));
        foreach (var e in e2.Take(20)) Console.WriteLine("  " + e);
        bad += e2.Count;
    }
    return bad == 0 ? 0 : 1;
}
if (mode == "ildiff")
{
    var refs = Refs(refDir); int diffs = 0;
    Moves = args.Contains("--moves");
    int hi = Array.IndexOf(args, "--helpers");
    if (hi >= 0)
    {
        HelperPlan = new Dictionary<string, string>();
        foreach (var raw in File.ReadAllLines(args[hi + 1]))
        {
            var l = raw.Split('#')[0].Trim(); if (l.Length == 0) continue;
            if (l.StartsWith("new ") && l.Contains("::") && !l.Contains("->")) { HelperNew.Add(l.Substring(4).Trim()); continue; } // feature mode: the field that holds the new object
            var pp = l.Split(new[] { "->" }, StringSplitOptions.None);
            if (pp.Length != 2 || !pp[0].Contains("::")) { Console.WriteLine("bad plan line: " + raw); return 2; }
            string to = pp[1].Trim(); int par = to.IndexOf('(');
            if (par >= 0)
            {
                // feature mode: "Owner::Method -> Dest (a, b)": the owner's members the method is now given as arguments
                if (!to.EndsWith(")")) { Console.WriteLine("bad plan line: " + raw); return 2; }
                HelperArgs[pp[0].Trim()] = to.Substring(par + 1, to.Length - par - 2).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
                to = to.Substring(0, par).Trim();
            }
            HelperPlan[pp[0].Trim()] = to;
        }
        args = args.Where((x, i) => i != hi && i != hi + 1).ToArray();
    }
    string dumpDir = args.Skip(3).FirstOrDefault(x => !x.StartsWith("--"));
    // a type's text -> its members: "" is the header with the fields, the rest are the methods by their first line
    Dictionary<string, List<string>> Members(string typeText)
    {
        var d = new Dictionary<string, List<string>>(); string cur = ""; d[cur] = new List<string>();
        foreach (var l in typeText.Split('\n'))
        {
            if (l.StartsWith("  method ")) { cur = l; d[cur] = new List<string>(); continue; }
            if (!l.StartsWith("    ")) { d[""].Add(l); continue; }
            d[cur].Add(l);
        }
        return d;
    }
    // Helper mode, optimised code only. With the object no longer loaded in front of a call, the compiler can keep a value
    // it uses again on the evaluation stack ("dup") where it stored it in a local before ("stloc", "ldloc"). Such a method
    // is the same program (the unoptimised compare proves that) with fewer instructions. This check holds a differing
    // method to exactly that: with the local loads, stores and "dup" left out, every other instruction is the same and
    // in the same order; no local was added; the method did not grow.
    bool TempsOnly(List<string> lb, List<string> la, out string why)
    {
        static List<string> Loc(string head) { int i = head.IndexOf(" locals "); return head.Substring(i + 8).Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(); }
        static string OpOf(string l) { var t = l.TrimStart(); t = t.Substring(t.IndexOf(' ') + 1); int sp = t.IndexOf(' '); return sp < 0 ? t : t.Substring(0, sp); }
        static bool Temp(string op) => op == "dup" || op.StartsWith("stloc") || (op.StartsWith("ldloc") && !op.StartsWith("ldloca"));
        static List<string> Rest(List<string> ls) => ls.Skip(1).Where(l => l.TrimStart().StartsWith("@") && !Temp(OpOf(l))).Select(l =>
        {
            var t = l.TrimStart(); t = t.Substring(t.IndexOf(' ') + 1);
            if (OpOf(l).StartsWith("ldloca")) return "ldloca";
            return System.Text.RegularExpressions.Regex.Replace(t, @"@\d+", "@");
        }).ToList();
        why = null;
        if (lb.Count == 0 || la.Count == 0 || !lb[0].Contains(" locals ") || !la[0].Contains(" locals ")) { why = "no body to compare"; return false; }
        var other = lb.Skip(1).Where(l => !l.TrimStart().StartsWith("@")).ToList();
        if (!other.SequenceEqual(la.Skip(1).Where(l => !l.TrimStart().StartsWith("@")))) { why = "lines that are not instructions differ"; return false; }
        var vb = Loc(lb[0]); var va = Loc(la[0]);
        foreach (var g in va.GroupBy(x => x)) if (g.Count() > vb.Count(x => x == g.Key)) { why = "a local of type " + g.Key + " was added"; return false; }
        int nb = lb.Count(l => l.TrimStart().StartsWith("@")), na = la.Count(l => l.TrimStart().StartsWith("@"));
        if (na > nb) { why = "the method grew"; return false; }
        var rb = Rest(lb); var ra = Rest(la);
        if (!rb.SequenceEqual(ra)) { int i = 0; while (i < rb.Count && i < ra.Count && rb[i] == ra[i]) i++; why = "another instruction differs: " + (i < rb.Count ? rb[i] : "(end)") + " / " + (i < ra.Count ? ra[i] : "(end)"); return false; }
        why = "instructions " + nb + " -> " + na + ", locals " + vb.Count + " -> " + va.Count;
        return true;
    }
    // Feature mode: a method of the hub that is not the same code any more, because it now reaches the feature through the
    // field that holds it (and passes it arguments, or tests before a call). The two bodies are lined up; what does not
    // line up is a hunk. The method passes if every hunk touches nothing but the feature:
    //   before: only instructions that name a moved member (and "this", or a constant stored straight into one);
    //   after:  only instructions that name a moved member or the holding field, a member the plan passes, "this", and
    //           what a test needs (a constant followed by a compare or a jump, the jump itself);
    // and if every jump of the lined-up part still lands on its partner. "loose" (unoptimised code): locals are compared
    // by kind, not by number, because the compiler adds a bool local for an added "if" there, which renumbers the rest.
    // The hunks come back as text to print: they are few and short, and they are meant to be read.
    Dictionary<string, List<string>> afterBodies = null; // the AFTER instructions of the new classes' methods, by signature
    bool TouchOnly(List<string> lb, List<string> la, bool loose, out List<string> show, out string why)
    {
        show = new List<string>(); why = null;
        static bool IsIns(string l) => l.StartsWith("    @");
        static string Strip(string l) { var t = l.TrimStart(); return t.Substring(t.IndexOf(' ') + 1).TrimEnd(); }
        var rx = new System.Text.RegularExpressions.Regex(@"@(\d+)"); var rloc = new System.Text.RegularExpressions.Regex(@"^(ldloca|ldloc|stloc)(\.s)?(\.\d| V\d+)?$");
        string Key(string t) { t = rx.Replace(t, "@"); return loose ? rloc.Replace(t, "$1") : t; }
        if (lb.Count == 0 || la.Count == 0 || !lb[0].Contains(" locals ") || !la[0].Contains(" locals ")) { why = "no body to compare"; return false; }
        if (lb[0] != la[0])
        {
            if (!loose) { why = "the locals differ"; return false; }
            static List<string> Loc(string h) => h.Substring(h.IndexOf(" locals ") + 8).Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            var vb = Loc(lb[0]); var va = Loc(la[0]);
            foreach (var x in vb) if (!va.Remove(x)) { why = "a local is gone"; return false; }
            if (va.Any(x => x != "System.Boolean")) { why = "a local was added that is not the bool of a test: " + string.Join(",", va); return false; }
        }
        var ib = lb.Where(IsIns).Select(Strip).ToList(); var ia = la.Where(IsIns).Select(Strip).ToList();
        var kb = ib.Select(Key).ToList(); var ka = ia.Select(Key).ToList();
        int nb = kb.Count, na = ka.Count, pre = 0, suf = 0;
        while (pre < nb && pre < na && kb[pre] == ka[pre]) pre++;
        while (suf < nb - pre && suf < na - pre && kb[nb - 1 - suf] == ka[na - 1 - suf]) suf++;
        int mb2 = nb - pre - suf, ma2 = na - pre - suf;
        var map = new Dictionary<int, int>(); // before -> after, for the instructions that line up
        for (int i = 0; i < pre; i++) map[i] = i;
        for (int i = 0; i < suf; i++) map[nb - 1 - i] = na - 1 - i;
        if ((long)mb2 * ma2 <= 16_000_000 && mb2 > 0 && ma2 > 0)
        {
            var L = new int[mb2 + 1, ma2 + 1];
            for (int i = mb2 - 1; i >= 0; i--) for (int j = ma2 - 1; j >= 0; j--) L[i, j] = kb[pre + i] == ka[pre + j] ? L[i + 1, j + 1] + 1 : Math.Max(L[i + 1, j], L[i, j + 1]);
            for (int i = 0, j = 0; i < mb2 && j < ma2;)
                if (kb[pre + i] == ka[pre + j]) { map[pre + i] = pre + j; i++; j++; } else if (L[i + 1, j] >= L[i, j + 1]) i++; else j++;
        }
        // hunks: the runs between partners
        var hunks = new List<(int b0, int b1, int a0, int a1)>(); // [b0, b1) and [a0, a1)
        for (int i = 0, j = 0; i < nb || j < na;)
        {
            if (i < nb && map.TryGetValue(i, out int pj) && pj == j) { i++; j++; continue; }
            int i0 = i, j0 = j;
            while (i < nb && !map.ContainsKey(i)) i++;
            int stop = i < nb ? map[i] : na; j = Math.Max(j, stop);
            hunks.Add((i0, i, j0, j));
        }
        if (hunks.Count == 0) { why = "only lines that are not instructions differ"; return false; }
        // jumps of the lined-up part
        foreach (var kv in map)
        {
            var tb = rx.Matches(ib[kv.Key]); var ta = rx.Matches(ia[kv.Value]);
            for (int q = 0; q < tb.Count; q++)
            {
                int x = int.Parse(tb[q].Groups[1].Value), y = int.Parse(ta[q].Groups[1].Value);
                if (map.TryGetValue(x, out int mx)) { if (mx != y) { why = "a jump lands elsewhere: " + ib[kv.Key] + " / " + ia[kv.Value]; return false; } continue; }
                var h = hunks.FirstOrDefault(h => x >= h.b0 && x < h.b1);
                if (h.b1 == 0 || y < h.a0 || y > h.a1) { why = "a jump into a changed part lands elsewhere: " + ib[kv.Key] + " / " + ia[kv.Value]; return false; }
            }
        }
        // the lines that are not instructions (exception handlers): the same once their places are carried over
        var ob2 = lb.Skip(1).Where(l => !IsIns(l)).Select(l => rx.Replace(l, mm => map.TryGetValue(int.Parse(mm.Groups[1].Value), out int z) ? "@" + z : "@?")).ToList();
        if (!ob2.SequenceEqual(la.Skip(1).Where(l => !IsIns(l)))) { why = "an exception handler moved"; return false; }
        // every hunk touches nothing but the feature
        var dests = new HashSet<string>(HelperPlan.Values);
        bool Names(string t, IEnumerable<string> owners) => owners.Any(o => t.Contains(" " + o + "::"));
        var holders = HelperNew.ToList(); // "Owner::field"
        var given = HelperArgs.SelectMany(kv => kv.Value.Select(n => kv.Key.Substring(0, kv.Key.IndexOf("::")) + "::" + n)).Distinct().ToList();
        static string OpOf(string t) { int sp = t.IndexOf(' '); return sp < 0 ? t : t.Substring(0, sp); }
        static bool Const(string op) => op.StartsWith("ldc.") || op == "ldnull";
        static bool Test(string op) => op == "ceq" || op.StartsWith("cgt") || op.StartsWith("clt") || (op.StartsWith("b") && op != "box" && op != "break");
        static bool Temp(string op) => op == "nop" || op.StartsWith("stloc") || (op.StartsWith("ldloc") && !op.StartsWith("ldloca"));
        // Optimised code (what ships): a changed part must be exactly one of three kinds. Returns what is wrong, or null and
        // the kind's name. The unoptimised code of the same source carries locals and "nop"s in these places, so there the
        // parts are only held to the looser rule below; the lined-up rest must match exactly in both.
        bool Holder(string t) => t.StartsWith("ldfld ") && holders.Any(x => t.EndsWith(" " + x));
        static bool Opposite(string a, string b, bool fl)
        {
            var p = fl ? new[] { ("ble", "bgt.un"), ("ble.un", "bgt"), ("blt", "bge.un"), ("blt.un", "bge"), ("beq", "bne.un") } : new[] { ("ble", "bgt"), ("blt", "bge"), ("beq", "bne.un") };
            return p.Any(x => (x.Item1 == a && x.Item2 == b) || (x.Item1 == b && x.Item2 == a)) || (a == "brtrue" && b == "brfalse") || (a == "brfalse" && b == "brtrue");
        }
        string StrictHunk(List<string> hb, List<string> ha, int a0, int a1, out string kind)
        {
            kind = null;
            // kind 1: a member that moved is now reached through the field that holds the object
            if (hb.Count == 0 && ha.Count == 1 && Holder(ha[0])) { kind = "the same member, reached through the field that holds the object"; return a0 > 0 && ia[a0 - 1] == "ldarg this" ? null : "the held object is not loaded from this"; }
            // kind 2: a statement on the feature's own state is now a call of a new method that is exactly that statement
            if (ha.Count == 1 && ha[0].StartsWith("call ") && HelperNewBody.TryGetValue(ha[0].Substring(5), out var nb0))
            {
                kind = "a call of a new method that is exactly the statement it replaces";
                return nb0.Count == hb.Count + 1 && nb0[nb0.Count - 1] == "ret" && nb0.Take(hb.Count).SequenceEqual(hb) && hb.Count > 0 ? null : "the new method " + ha[0].Substring(5) + " is not the code it replaces";
            }
            // kind 3: a call of a moved method, now given members of the hub, with or without the method's own first test in front
            if (hb.Count != 1 || !(hb[0].StartsWith("call ") || hb[0].StartsWith("callvirt ")) || ha.Count == 0) return "it is not one of the three kinds";
            string sigB = hb[0].Substring(hb[0].IndexOf(' ') + 1), last = ha[ha.Count - 1];
            if (!(last.StartsWith("call ") || last.StartsWith("callvirt "))) return "after, it does not end in the call";
            string sigA = last.Substring(last.IndexOf(' ') + 1);
            static string ClassName(string sig) { int sp = sig.IndexOf(' '), lp = sig.IndexOf('('); return sp < 0 || lp < sp ? null : sig.Substring(sp + 1, lp - sp - 1); }
            string cn = ClassName(sigB);
            if (cn == null || cn != ClassName(sigA)) return "after, another method is called";
            var plan = HelperPlan.FirstOrDefault(kv => kv.Value + "::" + kv.Key.Substring(kv.Key.IndexOf("::") + 2) == cn);
            if (plan.Key == null) return "the call is not of a method the plan moves";
            string owner = plan.Key.Substring(0, plan.Key.IndexOf("::"));
            var passed = HelperArgs.TryGetValue(plan.Key, out var pa1) ? pa1 : Array.Empty<string>();
            if (afterBodies == null || !afterBodies.TryGetValue(sigA, out var cb)) return "after, the called method was not found in the new class";
            int pos = 0; List<string> guard = null;
            if (Holder(ha[0]))
            {
                if (!(a0 > 0 && ia[a0 - 1] == "ldarg this")) return "the held object is not loaded from this";
                pos = 1;
                int br = ha.FindIndex(1, t => Test(OpOf(t)) && OpOf(t).StartsWith("b"));
                if (br >= 0)
                {
                    // holder; the test; a jump past the call; "this"; holder; the given members; the call
                    guard = ha.GetRange(1, br);
                    var mt = rx.Match(ha[br]);
                    if (!mt.Success || int.Parse(mt.Groups[1].Value) != a1) return "after, the test does not skip exactly the call";
                    if (br + 2 >= ha.Count || ha[br + 1] != "ldarg this" || !Holder(ha[br + 2])) return "after, the call is not made on the held object";
                    pos = br + 3;
                }
            }
            // the method's own parameters come first; the given members follow them, in the plan's order
            static int ParamCount(string sig) { string a = sig.Substring(sig.IndexOf('(') + 1); a = a.Substring(0, a.Length - 1); if (a.Length == 0) return 0; int n = 1, d = 0; foreach (char ch in a) { if (ch == '<') d++; else if (ch == '>') d--; else if (ch == ',' && d == 0) n++; } return n; }
            int own = ParamCount(sigB), propAt = -1, props = 0;
            for (int k = 0; k < passed.Length; k++)
            {
                string name = passed[k];
                if (pos + 1 >= ha.Count || ha[pos] != "ldarg this") return "after, a given member is not read from the hub (" + name + ")";
                string t = ha[pos + 1];
                bool isField = t.StartsWith("ldfld ") && t.EndsWith(" " + owner + "::" + name), isProp = t.StartsWith("call ") && t.EndsWith(" " + owner + "::get_" + name + "()");
                if (!isField && !isProp) return "after, the members are not given in the plan's order (" + name + " expected, found: " + t + ")";
                if (isProp) { props++; propAt = own + k; }
                pos += 2;
            }
            if (pos != ha.Count - 1) return "after, something else stands in front of the call";
            if (ParamCount(sigA) != own + passed.Length) return "after, the call has other arguments than its own and the given members";
            kind = passed.Length > 0 ? "the same call, now given " + string.Join(", ", passed) : "the same call";
            // A property that is given by value is now read at the call. It must be read on the same occasions as before: so
            // the method must read it first of all (straight after its own first test, when that test stands in front of the call)
            if (props > 1) return "more than one property is given by value: not supported";
            int g0 = guard == null ? 0 : guard.Count + 2;
            if (props == 1 && !(cb.Count > g0 && cb[g0] == "ldarg A" + propAt)) return "the property given by value is not the first thing the method reads" + (guard == null ? " (and no first test of the method stands in front of the call)" : " after its first test");
            if (guard == null) return passed.Length > 0 ? null : "after, the call differs for no reason the plan gives";
            // the test in front: the method's own first test, so the call is skipped exactly when the method would have returned at once
            int g = guard.Count;
            if (!sigA.StartsWith("System.Void ")) return "a call behind a test must return nothing";
            if (g < 2 || g > 3 || !(guard[0].StartsWith("ldfld ") && Names(guard[0], dests))) return "the test in front of the call does not read a field of the feature";
            if (g == 3 && !Const(OpOf(guard[1]))) return "the test in front of the call compares with something that is not a constant";
            bool fl = guard[0].StartsWith("ldfld System.Single ") || guard[0].StartsWith("ldfld System.Double ");
            if (g == 3 && !fl && !guard[0].StartsWith("ldfld System.Int32 ")) return "the test in front of the call is on a type this check does not know";
            if (cb.Count < g + 2 || cb[0] != "ldarg this") return "the called method does not start with a test";
            for (int i = 0; i < g - 1; i++) if (cb[1 + i] != guard[i]) return "the test in front of the call is not the method's own first test (" + guard[i] + " / " + cb[1 + i] + ")";
            var mc = rx.Match(cb[g]);
            if (!Opposite(OpOf(guard[g - 1]), OpOf(cb[g]), fl) || (g == 2 && Const(OpOf(guard[0])))) return "the test in front of the call is not the opposite of the method's own first test (" + OpOf(guard[g - 1]) + " / " + OpOf(cb[g]) + ")";
            if (!mc.Success || int.Parse(mc.Groups[1].Value) != g + 2 || cb[g + 1] != "ret") return "the called method's first test does not return at once";
            kind += ", behind the method's own first test (skipped exactly when the method would return at once)";
            return null;
        }
        foreach (var h in hunks)
        {
            string kindH = null;
            if (!loose)
            {
                var hb = ib.GetRange(h.b0, h.b1 - h.b0); var ha = ia.GetRange(h.a0, h.a1 - h.a0);
                string bad = StrictHunk(hb, ha, h.a0, h.a1, out kindH);
                if (bad != null) { why = "a changed part is not allowed: " + bad + ". Before [" + string.Join("; ", hb) + "] after [" + string.Join("; ", ha) + "]"; return false; }
            }
            for (int i = h.b0; i < h.b1; i++)
            {
                string t = ib[i], op = OpOf(t);
                bool ok = Names(t, dests) || t == "ldarg this" || (loose && Temp(op)) || (Const(op) && i + 1 < h.b1 && Names(ib[i + 1], dests));
                if (!ok) { why = "before, a changed part does something that is not the feature: " + t; return false; }
            }
            for (int j = h.a0; j < h.a1; j++)
            {
                string t = ia[j], op = OpOf(t);
                bool ok = Names(t, dests) || holders.Any(x => t.EndsWith(" " + x)) || given.Any(x => t.EndsWith(" " + x) || t.EndsWith(" " + x.Replace("::", "::get_") + "()")) || t == "ldarg this"
                    || Test(op) || (loose && Temp(op)) || (Const(op) && j + 1 < h.a1 && (Test(OpOf(ia[j + 1])) || Names(ia[j + 1], dests)));
                if (!ok) { why = "after, a changed part does something that is not the feature: " + t; return false; }
            }
            if (kindH != null) show.Add("      " + kindH + ":");
            show.Add("      before:" + (h.b1 == h.b0 ? " (nothing)" : ""));
            for (int i = h.b0; i < h.b1; i++) show.Add("        " + ib[i]);
            show.Add("      after:" + (h.a1 == h.a0 ? " (nothing)" : ""));
            for (int j = h.a0; j < h.a1; j++) show.Add("        " + rx.Replace(ia[j], mm => { int z = int.Parse(mm.Groups[1].Value); return "-> [" + (z < na ? ia[z] : "end") + "]" + (z >= h.a1 ? " (past this part)" : ""); }));
        }
        why = hunks.Count + (hunks.Count == 1 ? " place" : " places");
        return true;
    }
    var levels = HelperPlan != null ? new[] { OptimizationLevel.Debug, OptimizationLevel.Release } : new[] { OptimizationLevel.Release };
    int temps = 0, touches = 0;
    foreach (var level in levels)
    for (int k = 0; k < defineSets.Length; k++)
    {
        Opt = level; string tag = setNames[k] + (HelperPlan != null ? (level == OptimizationLevel.Debug ? " unoptimised" : " optimised") : "");
        var (b, eb, cb) = Compile(args[1], defineSets[k], refs); var (a, ea, ca) = Compile(args[2], defineSets[k], refs);
        if (b == null || a == null) { Console.WriteLine(tag + ": compile failed before=" + eb.Count + " after=" + ea.Count); foreach (var e in ea.Take(30)) Console.WriteLine("  " + e); diffs++; continue; }
        var ob = new List<string>(); var oa = new List<string>();
        SortedDictionary<string, string> db, da;
        if (HelperPlan != null)
        {
            HelperThis = HelperThrough = HelperCalls = 0; HelperNotes.Clear(); HelperAfterM.Clear(); HelperAfterF.Clear(); HelperNewBody.Clear();
            try { da = Dump(a, oa, Ordinals(ca)); } catch (Exception ex) { Console.WriteLine(tag + ": " + ex.Message); diffs++; continue; }
            afterBodies = new Dictionary<string, List<string>>();
            foreach (var dn in HelperPlan.Values.Distinct()) if (da.TryGetValue(dn, out var dtext)) foreach (var mm in Members(dtext)) if (mm.Key.Length > 0)
            {
                var hp = mm.Key.Trim().Split(' ');
                afterBodies[hp[1] + " " + hp[2]] = mm.Value.Where(l => l.StartsWith("    @")).Select(l => { var t = l.TrimStart(); return t.Substring(t.IndexOf(' ') + 1).TrimEnd(); }).ToList();
            }
            try { db = Dump(b, ob, Ordinals(cb), da); } catch (Exception ex) { Console.WriteLine(tag + ": " + ex.Message); diffs++; continue; }
            Console.WriteLine(tag + ": " + HelperPlan.Count + " members in the plan; " + HelperCalls + " calls of them; at " + HelperThis + " the load of \"this\" is gone, at " + HelperThrough + " the load of a held object");
            if (level == OptimizationLevel.Release && k == 0) foreach (var n in HelperNotes) Console.WriteLine("   " + n);
        }
        else { db = Dump(b, ob, Ordinals(cb)); da = Dump(a, oa, Ordinals(ca)); }
        int nd = 0, nt = 0, nh = 0;
        foreach (var kv in db)
        {
            if (!da.TryGetValue(kv.Key, out var av)) { Console.WriteLine(tag + " REMOVED type " + kv.Key); nd++; continue; }
            if (av != kv.Value)
            {
                if (HelperPlan != null)
                {
                    var mb = Members(kv.Value); var ma = Members(av); bool ok = mb.Count == ma.Count && mb.Keys.All(ma.ContainsKey) && mb[""].SequenceEqual(ma[""]);
                    var lines = new List<string>(); int ntHere = 0, nhHere = 0; bool feature = HelperNew.Count > 0 || HelperArgs.Count > 0, full = level == OptimizationLevel.Release && k == 0;
                    if (ok) foreach (var m in mb.Where(m => !m.Value.SequenceEqual(ma[m.Key])))
                    {
                        string mname = m.Key.Trim().Split(' ')[2], why = null;
                        if (feature && !HelperPlan.Values.Contains(kv.Key))
                        {
                            if (TouchOnly(m.Value, ma[m.Key], level == OptimizationLevel.Debug, out var show, out var whyT))
                            {
                                nhHere++; lines.Add("   reaches the feature differently: " + mname + "  (" + whyT + ")"); if (full) lines.AddRange(show.Select(x => "   " + x)); continue;
                            }
                            why = whyT;
                        }
                        if (level == OptimizationLevel.Release)
                        {
                            if (TempsOnly(m.Value, ma[m.Key], out var why2)) { ntHere++; lines.Add("   temporary kept on the stack: " + mname + "  " + why2); continue; }
                            why = (why != null ? why + "; " : "") + why2;
                        }
                        ok = false; lines.Add("   NOT an expected difference: " + m.Key.Trim() + ": " + (why ?? "the unoptimised code must be identical")); break;
                    }
                    if (ok) { nt += ntHere; nh += nhHere; foreach (var l in lines) Console.WriteLine(tag + l); continue; }
                    foreach (var l in lines.Where(l => l.StartsWith("   NOT"))) Console.WriteLine(tag + l);
                }
                nd++; Console.WriteLine(tag + " CHANGED type " + kv.Key);
                var lb = kv.Value.Split('\n'); var la = av.Split('\n'); var hb = new HashSet<string>(lb); var ha = new HashSet<string>(la);
                foreach (var l in lb.Where(l => !ha.Contains(l)).Take(12)) Console.WriteLine("   - " + l.Trim());
                foreach (var l in la.Where(l => !hb.Contains(l)).Take(12)) Console.WriteLine("   + " + l.Trim());
            }
        }
        foreach (var kv in da) if (!db.ContainsKey(kv.Key)) { Console.WriteLine(tag + " ADDED type " + kv.Key); nd++; }
        // order of the types Unity scans for [RuntimeInitializeOnLoadMethod] / execution order
        string RIO(List<string> order, SortedDictionary<string, string> d) => string.Join(" ", order.Where(t => d[t].Contains("RuntimeInitializeOnLoadMethodAttribute")));
        string rb = RIO(ob, db), ra = RIO(oa, da);
        Console.WriteLine(tag + ": types " + db.Count + " -> " + da.Count + ", differing " + nd + (nt > 0 ? ", methods that only hold a temporary differently " + nt : "") + (nh > 0 ? ", methods of the hub that reach the feature differently " + nh : "") + ", RuntimeInitializeOnLoad type order " + (rb == ra ? "same" : "CHANGED:\n   before " + rb + "\n   after  " + ra));
        if (dumpDir != null) { string dn = setNames[k] + (level == OptimizationLevel.Debug ? "_debug" : ""); Directory.CreateDirectory(dumpDir); File.WriteAllText(Path.Combine(dumpDir, dn + "_before.txt"), string.Concat(db.Values)); File.WriteAllText(Path.Combine(dumpDir, dn + "_after.txt"), string.Concat(da.Values)); }
        diffs += nd; temps += nt; touches += nh;
    }
    Opt = OptimizationLevel.Release;
    if (HelperPlan != null) Console.WriteLine("helper mode: maxstack is not compared; arguments are named by their place in the parameter list; instructions by their place in the method");
    if (Moves) Console.WriteLine("move mode: left out of the comparison are the source line numbers passed to [CallerLineNumber] (" + CallerLines / (2 * defineSets.Length * levels.Length) + " places in the game) and the field order of the compiler-made \"<>c\" classes");
    if (touches > 0) Console.WriteLine("feature mode: the moved methods are the same code with \"this\" as the new object; " + touches / (defineSets.Length * levels.Length) + " methods of the hub reach the feature differently; in the optimised code every changed part is exactly one of three kinds (the same member through the holding field; the same call, given hub members, with or without the method's own first test in front; a new method that is the statement it replaces), named and printed above");
    Console.WriteLine(diffs != 0 ? "IL DIFFERS (" + diffs + ")" : temps == 0 && touches == 0 ? "IL IDENTICAL" : touches == 0 ? "IL IDENTICAL without optimisation; optimised code identical except " + temps / defineSets.Length + " methods that got shorter (listed above)"
        : "IL IDENTICAL except where the hub reaches the feature (" + touches / (defineSets.Length * levels.Length) + " methods, printed above)" + (temps > 0 ? " and " + temps / defineSets.Length + " methods that got shorter" : ""));
    return diffs == 0 ? 0 : 1;
}
if (mode == "deps" || mode == "modules" || mode == "structure")
{
    // top-level type -> top-level types it uses (signatures, bodies, attributes, base types), plus the file each type lives in
    var refs = Refs(refDir);
    var (dll, errs, comp) = Compile(args[1], defineSets[0], refs);
    if (dll == null) { Console.WriteLine("compile failed"); return 1; }
    var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(dll), new ReaderParameters { AssemblyResolver = Resolver });
    string Top(TypeReference t)
    {
        while (t is TypeSpecification ts) t = ts.ElementType;
        if (t is GenericParameter) return null;
        while (t.DeclaringType != null) t = t.DeclaringType;
        return t.Scope == asm.MainModule || t.Module == asm.MainModule && t.Scope is ModuleDefinition ? t.FullName : null;
    }
    var edges = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
    void AddT(string from, TypeReference t)
    {
        if (t == null) return;
        if (t is GenericInstanceType g) foreach (var a in g.GenericArguments) AddT(from, a);
        var to = Top(t); if (to != null && to != from) edges[from].Add(to);
    }
    IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> ts) => ts.SelectMany(t => new[] { t }.Concat(All(t.NestedTypes)));
    foreach (var top in asm.MainModule.Types.Where(t => t.Name != "<Module>"))
    {
        edges[top.FullName] = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in All(new[] { top }))
        {
            AddT(top.FullName, t.BaseType);
            foreach (var i in t.Interfaces) AddT(top.FullName, i.InterfaceType);
            foreach (var ca in t.CustomAttributes) AddT(top.FullName, ca.AttributeType);
            foreach (var f in t.Fields) AddT(top.FullName, f.FieldType);
            foreach (var m in t.Methods)
            {
                AddT(top.FullName, m.ReturnType);
                foreach (var p in m.Parameters) AddT(top.FullName, p.ParameterType);
                if (!m.HasBody) continue;
                foreach (var v in m.Body.Variables) AddT(top.FullName, v.VariableType);
                foreach (var ins in m.Body.Instructions)
                {
                    switch (ins.Operand)
                    {
                        case MethodReference mr: AddT(top.FullName, mr.DeclaringType); AddT(top.FullName, mr.ReturnType); foreach (var p in mr.Parameters) AddT(top.FullName, p.ParameterType); if (mr is GenericInstanceMethod gm) foreach (var a in gm.GenericArguments) AddT(top.FullName, a); break;
                        case FieldReference fr: AddT(top.FullName, fr.DeclaringType); AddT(top.FullName, fr.FieldType); break;
                        case TypeReference tr: AddT(top.FullName, tr); break;
                    }
                }
            }
        }
    }
    // file of each type (from syntax)
    var files = new Dictionary<string, SortedSet<string>>();
    foreach (var tree in comp.SyntaxTrees)
    {
        var sm = comp.GetSemanticModel(tree);
        foreach (var td in tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax>().Where(x => x.Parent is not Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax))
        {
            var sym = sm.GetDeclaredSymbol(td) as INamedTypeSymbol; if (sym == null) continue;
            var n = CecilName(sym);
            if (!files.ContainsKey(n)) files[n] = new SortedSet<string>(StringComparer.Ordinal);
            files[n].Add(tree.FilePath);
        }
        foreach (var td in tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax>().Where(x => x.Parent is not Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax))
        {
            var sym = sm.GetDeclaredSymbol(td) as INamedTypeSymbol; if (sym == null) continue;
            var n = CecilName(sym); if (!files.ContainsKey(n)) files[n] = new SortedSet<string>(StringComparer.Ordinal); files[n].Add(tree.FilePath);
        }
    }
    edges.Remove("<PrivateImplementationDetails>");
    foreach (var kv in edges) kv.Value.RemoveWhere(x => x.StartsWith("<"));
    if (mode == "deps")
    {
        foreach (var kv in edges) Console.WriteLine("T\t" + kv.Key + "\t" + string.Join(";", files.TryGetValue(kv.Key, out var fs) ? fs : new SortedSet<string>()) + "\t" + string.Join(";", kv.Value));
        return 0;
    }
    // modules: folder of Assets/Scripts each type lives in (a partial type in several folders counts in each)
    string[] Mods(string t) => files.TryGetValue(t, out var fs) ? fs.Select(f => f.Replace('\\', '/').Split('/')[0]).Distinct().ToArray() : new string[0];
    if (mode == "structure")
    {
        // The structure lock: the build fails when the code's structure gets worse than the locked state (Docs/STRUCTURE.md).
        // It can only stay the same or get better: --tighten rewrites the lock after an improvement (it refuses while anything
        // is worse), --relock rewrites it whatever the state (only with Adi's OK, and say why in the commit message).
        string root = args[1];
        string lockPath = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : "../Guards/structure.lock";
        bool relock = args.Contains("--relock"), tighten = args.Contains("--tighten");
        const int Cap = 1000;                                    // lines: no new file above this
        int Ceil(int n) => (n / 100 + 1) * 100;                  // a file already above it is held at the next full hundred
        string Folder(string rel) { int i = rel.IndexOf('/'); return i < 0 ? "" : rel.Substring(0, i); }

        // ---- the lock ----
        var lk = File.Exists(lockPath) ? File.ReadAllLines(lockPath) : new string[0];
        var header = lk.TakeWhile(l => l.StartsWith("#")).ToList();
        var layer = new SortedDictionary<string, int>(StringComparer.Ordinal);   // folder -> its layer (0 = lowest); a folder may use the layers below its own
        var lEdges = new SortedSet<string>(StringComparer.Ordinal);                // the links that go up or sideways today: no new ones
        var lHub = new SortedDictionary<string, int[]>(StringComparer.Ordinal); var lHubUsers = new SortedSet<string>(StringComparer.Ordinal);
        var lBig = new SortedDictionary<string, int>(StringComparer.Ordinal); var lData = new SortedSet<string>(StringComparer.Ordinal);
        var lStatics = new SortedSet<string>(StringComparer.Ordinal); int lStaticCount = -1;
        var lRaw = new SortedSet<string>(StringComparer.Ordinal); int lRawCount = -1;   // files that call PlayerPrefs past Prefs (-1: a lock from before this rule)
        foreach (var raw in lk)
        {
            var l = raw.Trim(); if (l.Length == 0 || l[0] == '#') continue;
            var p = l.Split(' ');
            switch (p[0])
            {
                case "layer": for (int i = 2; i < p.Length; i++) layer[p[i]] = int.Parse(p[1]); break;
                case "edge": lEdges.Add(p[1] + " -> " + p[3]); break;
                case "hub": lHub[p[1]] = new[] { int.Parse(p[3]), int.Parse(p[5]), int.Parse(p[7]) }; break;
                case "hubuser": lHubUsers.Add(p[1] + " " + p[2]); break;
                case "big": lBig[p[1]] = int.Parse(p[2]); break;
                case "data": lData.Add(p[1]); break;
                case "statics": lStaticCount = int.Parse(p[1]); break;
                case "static": lStatics.Add(p[1]); break;
                case "rawprefs": lRawCount = int.Parse(p[1]); break;
                case "rawpref": lRaw.Add(p[1]); break;
                default: Console.WriteLine("structure: cannot read this line of " + lockPath + ": " + l); return 2;
            }
        }

        // ---- the code as it is now ----
        var src = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor/"))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToList();
        var nFolders = new SortedSet<string>(src.Select(Folder).Where(f => f != ""), StringComparer.Ordinal);
        var nLines = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var f in src) nLines[f] = File.ReadAllLines(Path.Combine(root, f)).Length;
        // a hub: a type whose parts lie in more than one folder (GameManager), or one the lock names as a hub
        var hubs = new SortedSet<string>(edges.Keys.Where(t => Mods(t).Length > 1 || lHub.ContainsKey(t)), StringComparer.Ordinal);
        var nHub = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        foreach (var h in hubs)
        {
            var td = asm.MainModule.Types.First(t => t.FullName == h);
            nHub[h] = new[] { Mods(h).Length, files[h].Count, td.Fields.Count(f => !f.HasConstant) };
        }
        var nHubUsers = new SortedSet<string>(StringComparer.Ordinal);
        var nEdges = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);   // "A -> B" -> examples "TypeA -> TypeB"
        foreach (var kv in edges)
        {
            if (hubs.Contains(kv.Key)) continue;                 // what a hub uses is not held against it: it is the place that wires the features up
            foreach (var to in kv.Value)
            {
                if (hubs.Contains(to)) { nHubUsers.Add(to + " " + kv.Key); continue; }
                foreach (var fm in Mods(kv.Key)) foreach (var tm in Mods(to)) if (fm != tm)
                {
                    if (layer.TryGetValue(fm, out int lf) && layer.TryGetValue(tm, out int lt) && lf > lt) continue;   // down the layers: always allowed
                    string e = fm + " -> " + tm;
                    if (!nEdges.TryGetValue(e, out var ex)) nEdges[e] = ex = new List<string>();
                    ex.Add(kv.Key + " -> " + to);
                }
            }
        }
        // statics any feature can change: public or internal, not const, not readonly (fields, and auto properties with such a setter)
        bool Open(TypeDefinition t) { for (; t != null; t = t.DeclaringType) { if (t.Name.StartsWith("<")) return false; if (t.IsNested && !(t.IsNestedPublic || t.IsNestedAssembly || t.IsNestedFamilyOrAssembly)) return false; } return true; }
        var nStatics = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in All(asm.MainModule.Types.Where(t => t.Name != "<Module>")))
        {
            if (!Open(t)) continue;
            foreach (var f in t.Fields) if (f.IsStatic && !f.HasConstant && !f.IsInitOnly && !f.Name.StartsWith("<") && (f.IsPublic || f.IsAssembly || f.IsFamilyOrAssembly)) nStatics.Add(t.FullName + "::" + f.Name);
            foreach (var pr in t.Properties) { var sm = pr.SetMethod; if (sm != null && sm.IsStatic && (sm.IsPublic || sm.IsAssembly || sm.IsFamilyOrAssembly) && t.Fields.Any(f => f.Name == "<" + pr.Name + ">k__BackingField")) nStatics.Add(t.FullName + "::" + pr.Name); }
        }

        // files that read or write saved values past Prefs, the game's one class for them (Core/Prefs.cs, structure step 5):
        // the ones that did when the rule came stay until their lane moves them; no other file may start
        var nRaw = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var tree in comp.SyntaxTrees)
        {
            string f = tree.FilePath.Replace('\\', '/'); if (f == "Core/Prefs.cs") continue;
            var sm = comp.GetSemanticModel(tree);
            if (tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax>().Any(id => id.Identifier.Text == "PlayerPrefs"
                && sm.GetSymbolInfo(id).Symbol is INamedTypeSymbol ts && ts.ToDisplayString() == "UnityEngine.PlayerPrefs")) nRaw.Add(f);
        }

        // ---- worse than the lock? ----
        var bad = new List<string>(); var better = new List<string>();
        foreach (var f in src.Where(f => Folder(f) == "")) bad.Add("FILE OUTSIDE THE FOLDERS: " + f + " lies directly in Assets/Scripts. Put it in its feature's folder.");
        foreach (var f in nFolders.Where(f => !layer.ContainsKey(f))) bad.Add("NEW FOLDER: Assets/Scripts/" + f + " (" + src.First(x => Folder(x) == f) + "). A file goes in the folder of its feature (Docs/CODEMAP.md); a new top folder needs a layer (Docs/STRUCTURE.md).");
        foreach (var e in nEdges.Where(e => !lEdges.Contains(e.Key))) bad.Add("NEW WRONG-WAY LINK: " + e.Key + " (" + string.Join("; ", e.Value.Take(4)) + (e.Value.Count > 4 ? "; ..." : "") + "). A folder uses only the layers below its own (Docs/STRUCTURE.md), and this link goes up or sideways. Pass the value in from the caller, or move the shared piece down a layer.");
        foreach (var h in nHub)
        {
            if (!lHub.TryGetValue(h.Key, out var was)) { bad.Add("TYPE SPREAD OVER FOLDERS: " + h.Key + " now has parts in " + h.Value[0] + " folders. Keep a type's files in one folder."); continue; }
            if (h.Value[0] > was[0]) bad.Add("HUB GREW: " + h.Key + " has parts in " + h.Value[0] + " folders (locked at " + was[0] + ").");
            if (h.Value[1] > was[1]) bad.Add("HUB GREW: " + h.Key + " has " + h.Value[1] + " files (locked at " + was[1] + "). A new feature is its own class in its own file, not a new part of " + h.Key + ".");
            if (h.Value[2] > was[2]) bad.Add("HUB GREW: " + h.Key + " has " + h.Value[2] + " fields (locked at " + was[2] + "). Keep new state in the feature's own class, and let " + h.Key + " hold one reference to it.");
            if (h.Value[0] < was[0] || h.Value[1] < was[1] || h.Value[2] < was[2]) better.Add(h.Key + ": " + was[0] + "/" + was[1] + "/" + was[2] + " -> " + h.Value[0] + "/" + h.Value[1] + "/" + h.Value[2] + " folders/files/fields");
        }
        foreach (var u in nHubUsers.Where(u => !lHubUsers.Contains(u))) bad.Add("NEW USE OF A HUB: " + u.Split(' ')[1] + " now uses " + u.Split(' ')[0] + ". A feature does not reach back into " + u.Split(' ')[0] + "; " + u.Split(' ')[0] + " passes it what it needs.");
        foreach (var f in nLines.Where(f => f.Value > Cap && !lData.Contains(f.Key)))
        {
            if (!lBig.TryGetValue(f.Key, out int max)) bad.Add("NEW BIG FILE: " + f.Key + " has " + f.Value + " lines (a file stays under " + Cap + "). Split it along its classes or its jobs.");
            else if (f.Value > max) bad.Add("BIG FILE GREW: " + f.Key + " has " + f.Value + " lines (held at " + max + "). Put the new code in a file of its own, or first move a part out.");
            else if (Ceil(f.Value) < max) better.Add(f.Key + ": " + f.Value + " lines (held at " + max + ")");
        }
        if (lStaticCount >= 0 && nStatics.Count > lStaticCount) bad.Add("MORE SHARED STATICS: " + nStatics.Count + " changeable public statics (locked at " + lStaticCount + "). New: " + string.Join(", ", nStatics.Where(x => !lStatics.Contains(x)).Take(8)) + ". Make it private or readonly, or keep it in the feature's own object.");
        if (lStaticCount < 0) bad.Add("NO LOCK: " + lockPath + " has no state yet.");
        if (lRawCount >= 0) foreach (var f in nRaw.Where(f => !lRaw.Contains(f))) bad.Add("SAVED VALUE PAST Prefs: " + f + " calls PlayerPrefs. Read and write saved values through Prefs (Core/Prefs.cs: the same calls, Prefs.GetInt for PlayerPrefs.GetInt), so one class knows how the game saves (Docs/STRUCTURE.md).");
        if (lRawCount < 0) better.Add("saved values: " + nRaw.Count + " files call PlayerPrefs past Prefs, not locked yet");
        foreach (var f in lRaw.Where(f => !nRaw.Contains(f))) better.Add("saved values now through Prefs: " + f);
        foreach (var e in lEdges.Where(e => !nEdges.ContainsKey(e))) better.Add("link gone: " + e);
        foreach (var u in lHubUsers.Where(u => !nHubUsers.Contains(u))) better.Add("hub use gone: " + u);
        foreach (var f in lBig.Keys.Where(f => !nLines.TryGetValue(f, out int n) || n <= Cap)) better.Add("no longer a big file: " + f);
        if (lStaticCount > nStatics.Count) better.Add("shared statics: " + lStaticCount + " -> " + nStatics.Count);

        if (relock || tighten)
        {
            if (tighten && bad.Count > 0) { foreach (var b in bad) Console.WriteLine(b); Console.WriteLine("structure: --tighten refused, " + bad.Count + " thing(s) are worse than the lock"); return 1; }
            var sb = new StringBuilder();
            foreach (var h in header) sb.Append(h).Append('\n');
            foreach (var f in lData) sb.Append("data ").Append(f).Append('\n');
            foreach (var g in layer.GroupBy(x => x.Value).OrderBy(g => g.Key)) sb.Append("layer ").Append(g.Key).Append(' ').Append(string.Join(" ", g.Select(x => x.Key))).Append('\n');
            foreach (var e in nEdges.Keys) sb.Append("edge ").Append(e).Append('\n');
            foreach (var h in nHub) sb.Append("hub ").Append(h.Key).Append(" folders ").Append(h.Value[0]).Append(" files ").Append(h.Value[1]).Append(" fields ").Append(h.Value[2]).Append('\n');
            foreach (var u in nHubUsers) sb.Append("hubuser ").Append(u).Append('\n');
            foreach (var f in nLines.Where(f => f.Value > Cap && !lData.Contains(f.Key))) sb.Append("big ").Append(f.Key).Append(' ').Append(tighten && lBig.TryGetValue(f.Key, out int max) ? Math.Min(max, Ceil(f.Value)) : Ceil(f.Value)).Append('\n');
            sb.Append("statics ").Append(nStatics.Count).Append('\n');
            foreach (var x in nStatics) sb.Append("static ").Append(x).Append('\n');
            sb.Append("rawprefs ").Append(nRaw.Count).Append('\n');
            foreach (var x in nRaw) sb.Append("rawpref ").Append(x).Append('\n');
            File.WriteAllText(lockPath, sb.ToString());
            Console.WriteLine("structure: lock written (" + (tighten ? "tightened" : "RELOCKED: say why in the commit message") + ")");
            return 0;
        }
        foreach (var b in bad) Console.WriteLine(b);
        if (bad.Count > 0) { Console.WriteLine("structure: FAIL, " + bad.Count + " thing(s) are worse than the lock. The rules and what to do: Docs/STRUCTURE.md"); return 1; }
        if (better.Count > 0) Console.WriteLine("structure got better (" + string.Join("; ", better.Take(12)) + (better.Count > 12 ? "; ..." : "") + "): keep it with sh Tools/Guards/structure_lock.sh --tighten");
        Console.WriteLine("structure: OK (" + nFolders.Count + " folders in " + layer.Values.Distinct().Count() + " layers, " + nEdges.Count + " old wrong-way links, " + nLines.Count(f => f.Value > Cap && !lData.Contains(f.Key)) + " files over " + Cap + " lines, " + nStatics.Count + " shared statics"
            + string.Concat(nHub.Select(h => "; " + h.Key + " " + h.Value[1] + " files / " + h.Value[2] + " fields")) + "; " + nRaw.Count + " files save past Prefs); nothing is worse than the lock");
        return 0;
    }
    var mdeps = new SortedDictionary<string, SortedDictionary<string, List<string>>>(StringComparer.Ordinal);
    foreach (var kv in edges)
        foreach (var fm in Mods(kv.Key))
        {
            if (!mdeps.ContainsKey(fm)) mdeps[fm] = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var to in kv.Value) foreach (var tm in Mods(to)) if (tm != fm)
            {
                if (!mdeps[fm].ContainsKey(tm)) mdeps[fm][tm] = new List<string>();
                mdeps[fm][tm].Add(kv.Key + " -> " + to);
            }
        }
    foreach (var kv in mdeps)
    {
        Console.WriteLine(kv.Key + " uses: " + (kv.Value.Count == 0 ? "-" : string.Join(", ", kv.Value.Select(x => x.Key + " (" + x.Value.Count + ")"))));
        foreach (var x in kv.Value) Console.WriteLine("    " + x.Key + ": " + string.Join("; ", x.Value.Take(6)) + (x.Value.Count > 6 ? "; ..." : ""));
    }
    // loops between folders (an assembly per folder needs none)
    var idx = new Dictionary<string, int>(); var low = new Dictionary<string, int>(); var st = new Stack<string>(); var on = new HashSet<string>(); int c = 0;
    var loops = new List<List<string>>();
    void Scc(string v)
    {
        idx[v] = low[v] = c++; st.Push(v); on.Add(v);
        if (mdeps.TryGetValue(v, out var outs)) foreach (var w in outs.Keys)
        {
            if (!idx.ContainsKey(w)) { Scc(w); low[v] = Math.Min(low[v], low[w]); }
            else if (on.Contains(w)) low[v] = Math.Min(low[v], idx[w]);
        }
        if (low[v] == idx[v]) { var comp2 = new List<string>(); string w2; do { w2 = st.Pop(); on.Remove(w2); comp2.Add(w2); } while (w2 != v); if (comp2.Count > 1) loops.Add(comp2); }
    }
    foreach (var v in mdeps.Keys) if (!idx.ContainsKey(v)) Scc(v);
    Console.WriteLine(loops.Count == 0 ? "no loops between folders: each folder could be its own assembly" :
        string.Join("\n", loops.Select(l => "LOOP (these folders use each other, so they cannot be separate assemblies yet): " + string.Join(" ", l.OrderBy(x => x, StringComparer.Ordinal)))));
    return 0;
}
if (mode == "keys")
{
    // every PlayerPrefs key the game reads or writes (constants folded; a key passed in through a helper's parameter is
    // followed to the helper's callers: Prefs, the game's one class for saved values, is such a helper, and a key counts
    // for the file that names it, not for Prefs.cs), compared with the list in Docs/SAVE-KEYS.md.
    // args: keys <Scripts> [SAVE-KEYS.md] [--write | --uses]. --uses prints every use (key, type, read or write, file,
    // member), sorted: the proof for a change that only moves calls is that this list stays the same.
    var refs = Refs(refDir);
    var (dll, errs, comp) = Compile(args[1], defineSets[0], refs);
    if (dll == null) { Console.WriteLine("compile failed: " + errs.Count + " errors"); return 1; }
    var found = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal); // key -> "Int Get File.cs" ...
    var unresolved = new List<string>();
    var invByMethod = new Dictionary<ISymbol, List<(Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax inv, SemanticModel sm)>>(SymbolEqualityComparer.Default);
    foreach (var tree in comp.SyntaxTrees)
    {
        var sm = comp.GetSemanticModel(tree);
        foreach (var inv in tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>())
        {
            var target = sm.GetSymbolInfo(inv).Symbol;
            if (target == null) continue;
            var key = target.OriginalDefinition;
            if (!invByMethod.TryGetValue(key, out var l)) invByMethod[key] = l = new();
            l.Add((inv, sm));
        }
    }
    IEnumerable<(string key, SyntaxNode at)> Values(Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax e, SemanticModel sm, int depth)
    {
        var cv = sm.GetConstantValue(e);
        if (cv.HasValue && cv.Value is string str) return new[] { (str, (SyntaxNode)e) };
        if (depth < 4 && sm.GetSymbolInfo(e).Symbol is IParameterSymbol p && p.ContainingSymbol is IMethodSymbol m && invByMethod.TryGetValue(m.OriginalDefinition, out var calls))
        {
            var res = new List<(string, SyntaxNode)>();
            foreach (var (ci, csm) in calls)
            {
                var a = ci.ArgumentList.Arguments.FirstOrDefault(x => x.NameColon?.Name.Identifier.Text == p.Name) ?? (p.Ordinal < ci.ArgumentList.Arguments.Count ? ci.ArgumentList.Arguments[p.Ordinal] : null);
                if (a == null) { if (p.HasExplicitDefaultValue && p.ExplicitDefaultValue is string dv) res.Add((dv, ci)); continue; }
                res.AddRange(Values(a.Expression, csm, depth + 1));
            }
            return res;
        }
        unresolved.Add(e.SyntaxTree.FilePath + ":" + (e.GetLocation().GetLineSpan().StartLinePosition.Line + 1) + " " + e);
        return new (string, SyntaxNode)[0];
    }
    // the member (method, property, field) a piece of code sits in
    string Member(SyntaxNode n)
    {
        foreach (var a in n.Ancestors())
            switch (a)
            {
                case Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax m: return m.Identifier.Text;
                case Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax c: return c.Identifier.Text + ".ctor";
                case Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax pr: return pr.Identifier.Text;
                case Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax f: return f.Declaration.Variables[0].Identifier.Text;
                case Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax t: return t.Identifier.Text;
            }
        return "?";
    }
    var uses = new List<string>();
    foreach (var tree in comp.SyntaxTrees)
    {
        var sm = comp.GetSemanticModel(tree);
        foreach (var inv in tree.GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>())
        {
            if (sm.GetSymbolInfo(inv).Symbol is not IMethodSymbol ms || ms.ContainingType?.ToDisplayString() != "UnityEngine.PlayerPrefs") continue;
            if (ms.Name == "Save" || ms.Name == "DeleteAll") continue;
            var a0 = inv.ArgumentList.Arguments[0].Expression;
            string what = ms.Name.StartsWith("Get") || ms.Name.StartsWith("Set") ? ms.Name.Substring(3) + " " + ms.Name.Substring(0, 3) : ms.Name;
            foreach (var (k, at) in Values(a0, sm, 0))
            {
                if (!found.TryGetValue(k, out var set)) found[k] = set = new SortedSet<string>(StringComparer.Ordinal);
                set.Add(what + " " + Path.GetFileName(at.SyntaxTree.FilePath));
                uses.Add(k + "\t" + what + "\t" + at.SyntaxTree.FilePath.Replace('\\', '/') + "\t" + Member(at));
            }
        }
    }
    unresolved.Sort(StringComparer.Ordinal);
    foreach (var u in unresolved) Console.WriteLine("key not a constant (list it by hand): " + u);
    string doc = args.Length > 2 && !args[2].StartsWith("--") ? args[2] : "../../Docs/SAVE-KEYS.md";
    string Type(SortedSet<string> uses) => string.Join("/", uses.Select(x => x.Split(' ')[0]).Where(x => x is "Int" or "Float" or "String").Distinct());
    if (args.Contains("--uses"))
    {
        uses.Sort(StringComparer.Ordinal);
        foreach (var u in uses) Console.WriteLine(u);
        return 0;
    }
    if (args.Contains("--write"))
    {
        var sb = new StringBuilder();
        foreach (var kv in found)
            sb.Append("| `").Append(kv.Key).Append("` | ").Append(Type(kv.Value)).Append(" | ")
              .Append(string.Join(", ", kv.Value.Select(x => x.Split(' ').Last()).Distinct())).Append(" |\n");
        Console.Write(sb.ToString());
        return 0;
    }
    if (!File.Exists(doc)) { Console.WriteLine("no " + doc); return 1; }
    // the table rows of the "## PlayerPrefs" section
    // plus the "## Online account" rows (listed by hand: mostly read through IMpStore, which this scan can't see)
    var listed = new HashSet<string>(); var byHand = new HashSet<string>(); bool inPrefs = false, inOnline = false;
    foreach (var l in File.ReadAllLines(doc))
    {
        if (l.StartsWith("## ")) { inPrefs = l.StartsWith("## PlayerPrefs"); inOnline = l.StartsWith("## Online account"); }
        else if (inPrefs && l.StartsWith("| `")) listed.Add(l.Substring(3, l.IndexOf('`', 3) - 3));
        else if (inOnline && l.StartsWith("| `")) byHand.Add(l.Substring(3, l.IndexOf('`', 3) - 3));
    }
    int bad = 0;
    foreach (var kv in found) if (!listed.Contains(kv.Key) && !byHand.Contains(kv.Key)) { bad++; Console.WriteLine("NOT LISTED: \"" + kv.Key + "\" (" + string.Join("; ", kv.Value) + "). A new save key? Add a row to " + doc + ". A renamed one? Old saves keep the old name: read the old key once and copy it."); }
    foreach (var k in listed) if (!found.ContainsKey(k)) { bad++; Console.WriteLine("LISTED BUT NOT IN THE CODE: \"" + k + "\". Removed on purpose? Then take its row out of " + doc + "."); }
    Console.WriteLine(bad == 0 ? "save keys OK: " + found.Count + " keys, all listed in " + Path.GetFileName(doc) : bad + " save key problem(s)");
    return bad == 0 ? 0 : 1;
}
if (mode == "split")
{
    // Moves named members (methods, nested types, properties with bodies) of a top-level type out of its file into new
    // "partial" files, text for text, so that the compiled code stays identical (prove it with ildiff). Fields, constants,
    // auto properties and constructors are refused: their order in the type follows the file order, and the order of
    // static initialisers with it. Plan file (paths relative to the Scripts dir; "#" starts a comment):
    //   file World/RealWorld.cs
    //   type RealWorld
    //   World/RealWorldRoads.cs: Roads Ribbon AddRibbonPair | what the new file holds (its header comment)
    // A name moves every member of that name (overloads). A name that is not there, or cannot move, stops the run:
    // nothing is written unless the whole plan is clean.
    string root = args[1]; bool dry = args.Contains("--dry");
    var po = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: defineSets[0]);
    var writes = new SortedDictionary<string, string>(StringComparer.Ordinal); var problems = new List<string>(); var report = new List<string>();
    string srcRel = null, typeName = null; var targets = new List<(string file, string[] names, string about)>();
    void Flush()
    {
        if (srcRel == null) return;
        if (typeName == null || targets.Count == 0) { problems.Add(srcRel + ": the plan needs a 'type' line and at least one target"); return; }
        string path = Path.Combine(root, srcRel);
        if (!File.Exists(path)) { problems.Add("no file " + srcRel); return; }
        string text = writes.TryGetValue(srcRel, out var pending) ? pending : File.ReadAllText(path);   // a second block on the same file goes on from the first
        var cu = CSharpSyntaxTree.ParseText(text, po, srcRel).GetCompilationUnitRoot();
        bool top = typeName == "*";                               // "type *": move whole top-level types of the file (no wrapper in the new file)
        var tds = cu.Members.OfType<Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax>().Where(t => t.Identifier.Text == typeName).ToList();
        if (!top && tds.Count != 1) { problems.Add(srcRel + ": expected one top-level type " + typeName + " outside any namespace, found " + tds.Count); return; }
        var td = top ? null : tds[0];
        // "type *" in a file that is one namespace block (the Physics files): the types of that namespace, and the new file gets the same block
        var ns = top && cu.Members.Count == 1 ? cu.Members[0] as Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax : null;
        var members = ns != null ? ns.Members : top ? cu.Members : td.Members;
        if (cu.ContainsDiagnostics && cu.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)) { problems.Add(srcRel + ": does not parse"); return; }
        // #if depth at a position: a member inside a conditional block must stay where it is
        var dirs = cu.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsDirective).ToList();
        int Depth(int pos) => dirs.Where(d => d.SpanStart < pos).Sum(d => d.IsKind(SyntaxKind.IfDirectiveTrivia) || d.IsKind(SyntaxKind.RegionDirectiveTrivia) ? 1 : d.IsKind(SyntaxKind.EndIfDirectiveTrivia) || d.IsKind(SyntaxKind.EndRegionDirectiveTrivia) ? -1 : 0);
        string NameOf(Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax m) => m switch
        {
            Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax x => x.Identifier.Text,
            Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax x => x.Identifier.Text,
            Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax x => x.Identifier.Text,
            Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax x => x.Identifier.Text,
            Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax x => string.Join(",", x.Declaration.Variables.Select(v => v.Identifier.Text)),
            _ => null
        };
        string WhyNot(Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax m)
        {
            if (m is Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax pr)
            {
                if (pr.Initializer != null) return "a property with an initialiser";
                if (pr.AccessorList != null && pr.AccessorList.Accessors.Any(a => a.Body == null && a.ExpressionBody == null)) return "an auto property (it has a hidden field)";
            }
            else if (!(m is Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax || m is Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax || m is Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax)) return "a " + m.Kind() + " (only methods, nested types and properties with bodies move)";
            if (m.GetLeadingTrivia().Any(t => t.IsDirective) || m.GetTrailingTrivia().Any(t => t.IsDirective)) return "next to a # directive";
            if (Depth(m.SpanStart) != 0) return "inside an #if or #region block";
            return null;
        }
        var cuts = new List<(int start, int end)>(); var used = new HashSet<string>();
        foreach (var (file, names, about) in targets)
        {
            if (File.Exists(Path.Combine(root, file)) || writes.ContainsKey(file)) { problems.Add(file + " is already there (run the plan on a tree that is not split yet)"); continue; }
            var body = new StringBuilder(); int moved = 0, movedLines = 0;
            foreach (var n in names) if (!used.Add(n)) problems.Add(srcRel + ": " + n + " is listed twice");
            foreach (var n in names) if (!members.Any(m => NameOf(m) == n)) problems.Add(srcRel + ": no member " + n + " in " + typeName + " (the plan is out of date)");
            foreach (var m in members)
            {
                string n = NameOf(m); if (n == null || !names.Contains(n)) continue;
                string why = WhyNot(m); if (why != null) { problems.Add(srcRel + ": " + n + " cannot move: it is " + why); continue; }
                body.Append(text, m.FullSpan.Start, m.FullSpan.Length); cuts.Add((m.FullSpan.Start, m.FullSpan.End)); moved++;
                movedLines += text.Substring(m.FullSpan.Start, m.FullSpan.Length).Count(ch => ch == '\n');
            }
            string nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var sb = new StringBuilder();
            sb.Append("// ").Append(Path.GetFileName(file)).Append(" — ").Append(about.Length > 0 ? about + " " : "").Append(top ? "Moved" : "Part of " + typeName + " (partial class), moved").Append(" out of ").Append(Path.GetFileName(srcRel)).Append(" as it was: no code changed (structure step 2, Docs/STRUCTURE.md).").Append(nl);
            foreach (var u in cu.Usings) sb.Append(u.ToString().Trim()).Append(nl);
            sb.Append(nl);
            if (ns != null) sb.Append("namespace ").Append(ns.Name.ToString()).Append(nl).Append('{').Append(nl);
            if (!top)
            {
                string mods = string.Join(" ", td.Modifiers.Select(x => x.Text).Where(x => x != "partial"));
                sb.Append(mods).Append(mods.Length > 0 ? " " : "").Append("partial ").Append(td.Keyword.Text).Append(' ').Append(td.Identifier.Text).Append(td.TypeParameterList?.ToString() ?? "").Append(nl).Append('{').Append(nl);
            }
            string b = body.ToString().TrimStart('\r', '\n');
            sb.Append(b); if (!b.EndsWith("\n")) sb.Append(nl);
            if (!top || ns != null) sb.Append('}').Append(nl);
            writes[file] = sb.ToString();
            report.Add("  " + file + ": " + moved + " members, " + movedLines + " lines");
        }
        // the source without the moved members, and "partial" on the type
        var src = new StringBuilder(text);
        foreach (var c in cuts.OrderByDescending(c => c.start)) src.Remove(c.start, c.end - c.start);
        if (!top && !td.Modifiers.Any(x => x.Text == "partial")) src.Insert(td.Keyword.SpanStart, "partial ");
        writes[srcRel] = src.ToString();
        report.Add("  " + srcRel + ": " + text.Count(ch => ch == '\n') + " -> " + src.ToString().Count(ch => ch == '\n') + " lines");
    }
    foreach (var raw in File.ReadAllLines(args[2]))
    {
        var l = raw.Split('#')[0].Trim(); if (l.Length == 0) continue;
        string about = ""; int bar = l.IndexOf('|'); if (bar >= 0) { about = l.Substring(bar + 1).Trim(); l = l.Substring(0, bar).Trim(); }
        if (l.StartsWith("file ")) { Flush(); srcRel = l.Substring(5).Trim(); typeName = null; targets = new List<(string, string[], string)>(); }
        else if (l.StartsWith("type ")) typeName = l.Substring(5).Trim();
        else if (l.Contains(':')) { int i = l.IndexOf(':'); targets.Add((l.Substring(0, i).Trim(), l.Substring(i + 1).Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries), about)); }
        else { Console.WriteLine("split: cannot read this plan line: " + l); return 2; }
    }
    Flush();
    if (problems.Count > 0) { foreach (var x in problems) Console.WriteLine(x); Console.WriteLine("split: stopped, nothing written (" + problems.Count + " problem(s))"); return 1; }
    foreach (var x in report) Console.WriteLine(x);
    if (!dry) foreach (var w in writes) File.WriteAllText(Path.Combine(root, w.Key), w.Value);
    Console.WriteLine(dry ? "split: plan is clean (dry run, nothing written)" : "split: done, " + writes.Count + " files written. Now prove it: ildiff must print IL IDENTICAL");
    return 0;
}
Console.WriteLine("unknown mode"); return 2;

// what a piece of code can write and read (ildiff, feature mode: Effects)
sealed class Fx { public HashSet<string> W = new HashSet<string>(), R = new HashSet<string>(); public bool wRef, rRef; public string unknown; }
