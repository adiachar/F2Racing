// UnityRefs.cs — the Unity API the check compiles against.
// The UnityEngine.Modules NuGet package holds Unity 2021.3's reference assemblies. The game targets Unity 6000.0, and uses a
// handful of members 2021.3 does not have. They are added here to copies of the reference assemblies (metadata only, in
// obj/unityrefs), so the game compiles with zero errors. When a new Unity 6 API shows up as an error in this tool (and the
// cloud build is fine), add it below. Nothing here is ever built into the game.
using Mono.Cecil;
using Mono.Cecil.Cil;

static class UnityRefs
{
    public static string Dir()
    {
        string src = typeof(UnityRefs).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "UnityRefs").Value;
        string dst = Path.Combine(AppContext.BaseDirectory, "unityrefs");
        string stamp = Path.Combine(dst, "patched.v2");
        if (File.Exists(stamp)) return dst;
        Directory.CreateDirectory(dst);
        foreach (var f in Directory.GetFiles(src, "*.dll")) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
        var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(src);
        var rp = new ReaderParameters { AssemblyResolver = res };

        var core = AssemblyDefinition.ReadAssembly(Path.Combine(src, "UnityEngine.CoreModule.dll"), rp);
        var m = core.MainModule;
        var valueType = new TypeReference("System", "ValueType", m, m.TypeSystem.CoreLibrary);
        // struct RefreshRate { uint numerator, denominator; double value; } and Resolution.refreshRateRatio (Unity 2022.2+)
        var rr = new TypeDefinition("UnityEngine", "RefreshRate", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, m.ImportReference(valueType));
        rr.Fields.Add(new FieldDefinition("numerator", FieldAttributes.Public, m.TypeSystem.UInt32));
        rr.Fields.Add(new FieldDefinition("denominator", FieldAttributes.Public, m.TypeSystem.UInt32));
        rr.Fields.Add(new FieldDefinition("value", FieldAttributes.Public, m.TypeSystem.Double));
        m.Types.Add(rr);
        m.GetType("UnityEngine.Resolution").Fields.Add(new FieldDefinition("refreshRateRatio", FieldAttributes.Public, rr));
        // FrameTiming CPU thread times and FrameTimingManager.IsFeatureEnabled (Unity 2022.1+)
        var ft = m.GetType("UnityEngine.FrameTiming");
        foreach (var n in new[] { "cpuMainThreadFrameTime", "cpuRenderThreadFrameTime", "cpuMainThreadPresentWaitTime" })
            ft.Fields.Add(new FieldDefinition(n, FieldAttributes.Public, m.TypeSystem.Double));
        var ife = new MethodDefinition("IsFeatureEnabled", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, m.TypeSystem.Boolean);
        ife.Body.GetILProcessor().Emit(OpCodes.Ldc_I4_0); ife.Body.GetILProcessor().Emit(OpCodes.Ret);
        m.GetType("UnityEngine.FrameTimingManager").Methods.Add(ife);
        // QualitySettings.globalTextureMipmapLimit (Unity 2022.2+)
        m.GetType("UnityEngine.QualitySettings").Fields.Add(new FieldDefinition("globalTextureMipmapLimit", FieldAttributes.Public | FieldAttributes.Static, m.TypeSystem.Int32));
        // Handheld (only in the Android/iOS player's UnityEngine)
        var hh = new TypeDefinition("UnityEngine", "Handheld", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, m.TypeSystem.Object);
        var vib = new MethodDefinition("Vibrate", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, m.TypeSystem.Void);
        vib.Body.GetILProcessor().Emit(OpCodes.Ret); hh.Methods.Add(vib); m.Types.Add(hh);
        core.Write(Path.Combine(dst, "UnityEngine.CoreModule.dll"));

        // Physics.simulationMode / SimulationMode (Unity 2022.2+)
        var phys = AssemblyDefinition.ReadAssembly(Path.Combine(src, "UnityEngine.PhysicsModule.dll"), rp);
        var pm = phys.MainModule;
        var sm = new TypeDefinition("UnityEngine", "SimulationMode", TypeAttributes.Public | TypeAttributes.Sealed, pm.ImportReference(new TypeReference("System", "Enum", pm, pm.TypeSystem.CoreLibrary)));
        sm.Fields.Add(new FieldDefinition("value__", FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName, pm.TypeSystem.Int32));
        int k = 0;
        foreach (var n in new[] { "FixedUpdate", "Update", "Script" })
            sm.Fields.Add(new FieldDefinition(n, FieldAttributes.Public | FieldAttributes.Static | FieldAttributes.Literal | FieldAttributes.HasDefault, sm) { Constant = k++ });
        pm.Types.Add(sm);
        pm.GetType("UnityEngine.Physics").Fields.Add(new FieldDefinition("simulationMode", FieldAttributes.Public | FieldAttributes.Static, sm));
        phys.Write(Path.Combine(dst, "UnityEngine.PhysicsModule.dll"));

        // AndroidJNI.NewDirectByteBuffer(NativeArray<byte>) (Unity 2022.2+; the replay's video export, VideoExport.cs)
        var jni = AssemblyDefinition.ReadAssembly(Path.Combine(src, "UnityEngine.AndroidJNIModule.dll"), rp);
        var jm = jni.MainModule;
        var nab = new GenericInstanceType(jm.ImportReference(core.MainModule.GetType("Unity.Collections.NativeArray`1")));
        nab.GenericArguments.Add(jm.TypeSystem.Byte);
        var ndb = new MethodDefinition("NewDirectByteBuffer", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, jm.TypeSystem.IntPtr);
        ndb.Parameters.Add(new ParameterDefinition("buffer", ParameterAttributes.None, nab));
        ndb.Body.GetILProcessor().Emit(OpCodes.Ldc_I4_0); ndb.Body.GetILProcessor().Emit(OpCodes.Conv_I); ndb.Body.GetILProcessor().Emit(OpCodes.Ret);
        jm.GetType("UnityEngine.AndroidJNI").Methods.Add(ndb);
        jni.Write(Path.Combine(dst, "UnityEngine.AndroidJNIModule.dll"));

        File.WriteAllText(stamp, "ok");
        return dst;
    }
}
