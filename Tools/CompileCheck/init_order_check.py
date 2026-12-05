# Checks that re-ordered field initialisers of a partial class are independent of each other.
# usage: init_order_check.py <dumpdir> <Type> ; reads <plat>_before.txt / _after.txt made by Verify ildiff.
# Splits .cctor / .ctor into one segment per stored field and reports, per segment, the fields of the type it reads and the
# methods it calls. Independent = no segment reads a field another segment stores, and every call is a constructor or a
# known side-effect-free helper. Also checks the after segments are the before segments, re-ordered, unchanged.
import re, sys
d, T = sys.argv[1], sys.argv[2]
ok = True
for plat in ("Android", "WebGL"):
    for which in (".cctor", ".ctor"):
        segs = {}
        for side in ("before", "after"):
            txt = open(f"{d}/{plat}_{side}.txt").read()
            tb = [t for t in re.split(r"(?m)^(?=type )", txt) if t.startswith(f"type {T} ")][0]
            m = re.search(r"(?m)^  method System\.Void " + re.escape(T) + "::" + re.escape(which) + r"\(\) .*\n((?:    .*\n)*)", tb)
            body = [l.split(" ", 1)[1] if " " in l.strip() else l for l in m.group(1).split("\n") if l.strip().startswith("@")]
            ops = [re.sub(r"^@\d+ ", "", l.strip()) for l in m.group(1).split("\n") if l.strip().startswith("@")]
            cur, out = [], []
            for o in ops:
                cur.append(o)
                if re.match(r"(stsfld|stfld) .* " + re.escape(T) + "::", o): out.append(cur); cur = []
            segs[side] = (out, cur)
        (sb, tailb), (sa, taila) = segs["before"], segs["after"]
        key = lambda s: "\n".join(s)
        # branch targets (@offset) inside a segment shift when segments move: compare with offsets stripped
        norm = lambda s: "\n".join(re.sub(r"@\d+", "@", x) for x in s)
        same_multiset = sorted(map(norm, sb)) == sorted(map(norm, sa))
        stored = {re.search(T + r"::(\S+)", s[-1]).group(1) for s in sb}
        problems = []
        for s in sb:
            tgt = re.search(T + r"::(\S+)", s[-1]).group(1)
            for o in s[:-1]:
                mm = re.match(r"(ldsfld|ldsflda|ldfld|ldflda) .* " + re.escape(T) + r"::(\S+)", o)
                if mm and mm.group(2) in stored and mm.group(2) != tgt: problems.append(f"{tgt} reads {mm.group(2)}")
                mc = re.match(r"(call|callvirt) (.*)", o)
                if mc and "::.ctor(" not in mc.group(2) and "InitializeArray" not in mc.group(2): problems.append(f"{tgt} calls {mc.group(2)}")
        print(f"{plat} {T}::{which}: {len(sb)} initialisers, re-ordered only: {same_multiset}, tail same: {tailb == taila}, order same: {list(map(norm, sb)) == list(map(norm, sa))}")
        for p in problems: print("   check:", p)
        if not same_multiset or tailb != taila: ok = False
print("INIT ORDER", "OK (see 'check' lines: each must be read by hand)" if ok else "FAIL")
