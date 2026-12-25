// CompileCheck — compiles the game scripts outside Unity, in seconds (see README.md).
//   dotnet run -c Release                                   full compile of ../../Assets/Scripts (Android and WebGL defines)
//   dotnet run -c Release -- compile <Scripts dir>
//   dotnet run -c Release -- asm <Scripts dir> <folder> [name]   can the folder be an assembly of its own (structure step 7)
//   dotnet run -c Release -- ildiff <before Scripts> <after Scripts> [dumpDir] [--moves]   compiled code of two trees, method by method
//                                                           (--moves: for a step that moves code between files, see "Move mode" below)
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
(byte[] dll, List<Diagnostic> errs, CSharpCompilation comp) Compile(string dir, string[] defines, List<MetadataReference> refs, IEnumerable<string> files = null, string name = "Assembly-CSharp")
{
    var po = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: defines);
    files ??= Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor/"));
    var ts = files.OrderBy(f => f, StringComparer.Ordinal).Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), po, Path.GetRelativePath(dir, f))).ToList();
    var c = CSharpCompilation.Create(name, ts, refs, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, deterministic: true, optimizationLevel: OptimizationLevel.Release));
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
    return NT(el.ReturnType) + " " + NT(m.DeclaringType) + "::" + NormName(m.Name, m.DeclaringType) + gen + "(" + string.Join(",", el.Parameters.Select(p => NT(p.ParameterType))) + ")";
}
string NF(FieldReference f) => NT(f.FieldType) + " " + NT(f.DeclaringType) + "::" + NormName(f.Name, f.DeclaringType);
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
SortedDictionary<string, string> Dump(byte[] dll, List<string> typeOrder, Dictionary<string, string[]> ord)
{
    Ord = ord;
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
            sb.Append("  field ").Append(NT(f.FieldType)).Append(' ').Append(NormName(f.Name, t)).Append(' ').Append(f.Attributes)
              .Append(f.HasConstant ? " = " + Op(f.Constant) : "").Append(f.InitialValue is { Length: > 0 } iv ? " init " + Convert.ToBase64String(iv) : "").Append(CA(f.CustomAttributes)).Append('\n');
        foreach (var p in t.Properties.OrderBy(p => p.FullName, StringComparer.Ordinal)) sb.Append("  prop ").Append(NT(p.PropertyType) + " " + p.Name).Append(CA(p.CustomAttributes)).Append('\n');
        foreach (var e in t.Events.OrderBy(p => p.FullName, StringComparer.Ordinal)) sb.Append("  event ").Append(e.FullName).Append('\n');
        foreach (var m in t.Methods.Select(m => (m, n: NM(m))).OrderBy(x => x.n, StringComparer.Ordinal).Select(x => x.m))
        {
            sb.Append("  method ").Append(NM(m)).Append(' ').Append(m.Attributes).Append(' ').Append(m.ImplAttributes).Append(CA(m.CustomAttributes));
            foreach (var p in m.Parameters) if (p.HasConstant || p.HasCustomAttributes) sb.Append(" p" + p.Index + (p.HasConstant ? "=" + Op(p.Constant) : "") + CA(p.CustomAttributes));
            sb.Append('\n');
            if (!m.HasBody) continue;
            var b = m.Body;
            sb.Append("    maxstack ").Append(b.MaxStackSize).Append(" init ").Append(b.InitLocals).Append(" locals ").Append(string.Join(",", b.Variables.Select(v => NT(v.VariableType)))).Append('\n');
            if (Moves) { InsIndex = new Dictionary<Instruction, int>(); foreach (var ins in b.Instructions) InsIndex[ins] = InsIndex.Count; }
            foreach (var ins in b.Instructions)
            {
                if (Moves && IsCallerLine(ins)) { CallerLines++; sb.Append("    @").Append(InsIndex[ins]).Append(" ldc.i4 <caller line>\n"); continue; }
                string opn = Moves && ins.OpCode.OperandType == OperandType.ShortInlineBrTarget ? ins.OpCode.Name.Substring(0, ins.OpCode.Name.Length - 2) : ins.OpCode.Name;
                sb.Append("    @").Append(Moves ? InsIndex[ins] : ins.Offset).Append(' ').Append(opn).Append(' ').Append(Op(ins.Operand)).Append('\n');
            }
            foreach (var h in b.ExceptionHandlers) sb.Append("    eh ").Append(h.HandlerType).Append(' ').Append(Op(h.TryStart)).Append(' ').Append(Op(h.TryEnd)).Append(' ').Append(Op(h.HandlerStart)).Append(' ').Append(Op(h.HandlerEnd)).Append(' ').Append(Op(h.FilterStart)).Append(' ').Append(NT(h.CatchType)).Append('\n');
        }
        res[tn] = sb.ToString();
    }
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
    string dumpDir = args.Skip(3).FirstOrDefault(x => !x.StartsWith("--"));
    for (int k = 0; k < defineSets.Length; k++)
    {
        var (b, eb, cb) = Compile(args[1], defineSets[k], refs); var (a, ea, ca) = Compile(args[2], defineSets[k], refs);
        if (b == null || a == null) { Console.WriteLine(setNames[k] + ": compile failed before=" + eb.Count + " after=" + ea.Count); foreach (var e in ea.Take(30)) Console.WriteLine("  " + e); diffs++; continue; }
        var ob = new List<string>(); var oa = new List<string>();
        var db = Dump(b, ob, Ordinals(cb)); var da = Dump(a, oa, Ordinals(ca));
        int nd = 0;
        foreach (var kv in db)
        {
            if (!da.TryGetValue(kv.Key, out var av)) { Console.WriteLine(setNames[k] + " REMOVED type " + kv.Key); nd++; continue; }
            if (av != kv.Value)
            {
                nd++; Console.WriteLine(setNames[k] + " CHANGED type " + kv.Key);
                var lb = kv.Value.Split('\n'); var la = av.Split('\n'); var hb = new HashSet<string>(lb); var ha = new HashSet<string>(la);
                foreach (var l in lb.Where(l => !ha.Contains(l)).Take(12)) Console.WriteLine("   - " + l.Trim());
                foreach (var l in la.Where(l => !hb.Contains(l)).Take(12)) Console.WriteLine("   + " + l.Trim());
            }
        }
        foreach (var kv in da) if (!db.ContainsKey(kv.Key)) { Console.WriteLine(setNames[k] + " ADDED type " + kv.Key); nd++; }
        // order of the types Unity scans for [RuntimeInitializeOnLoadMethod] / execution order
        string RIO(List<string> order, SortedDictionary<string, string> d) => string.Join(" ", order.Where(t => d[t].Contains("RuntimeInitializeOnLoadMethodAttribute")));
        string rb = RIO(ob, db), ra = RIO(oa, da);
        Console.WriteLine(setNames[k] + ": types " + db.Count + " -> " + da.Count + ", differing " + nd + ", RuntimeInitializeOnLoad type order " + (rb == ra ? "same" : "CHANGED:\n   before " + rb + "\n   after  " + ra));
        if (dumpDir != null) { Directory.CreateDirectory(dumpDir); File.WriteAllText(Path.Combine(dumpDir, setNames[k] + "_before.txt"), string.Concat(db.Values)); File.WriteAllText(Path.Combine(dumpDir, setNames[k] + "_after.txt"), string.Concat(da.Values)); }
        diffs += nd;
    }
    if (Moves) Console.WriteLine("move mode: left out of the comparison are the source line numbers passed to [CallerLineNumber] (" + CallerLines / (2 * defineSets.Length) + " places in the game) and the field order of the compiler-made \"<>c\" classes");
    Console.WriteLine(diffs == 0 ? "IL IDENTICAL" : "IL DIFFERS (" + diffs + ")");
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
