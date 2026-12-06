// DriverArms.cs — the player's arms in the car from the menu driver (Adi: the cockpit's grey blocky gloves -> the real red
// gloves and suit sleeves): Resources/People2/arms.bytes, made off-line by Tools/Anim/cockpit_arms.py from the pack driver
// (people2.bytes "Driver": its sleeves and gloves, the fingers closed round the steering wheel's grips, posed on
// DriverModel's arm bones at the rest wheel). Two parts skinned to DriverGeo's 8 bones (only the 6 arm bones used):
//   Near: the cockpit / halo / close-ups (glove LOD 0 + sleeves LOD 1, ~4.2k triangles),
//   Far:  every other view (LOD 2, ~0.4k triangles);
//   Wave: the open right glove for the win wave (DriverWave.cs: unskinned, in its own frame), optional;
//   HelmetNear / HelmetFar: the menu driver's helmet (LOD 0 / 1, unskinned, in the helmet stand-in's frame), optional.
// DriverModel draws each on its own renderer beside the driver mesh (People2Hero / People2), one of near / far at a time.
// GripInHand: where these gloves hold the grip in the hand's frame (DriverGeo.WristOf: DriverModel's IK puts the wrist
// so this point is on the grip). Bind: the bones at the rest wheel the vertices were posed on (DriverModel checks its
// own bind pose against it). The vertex attributes are People2's: atlas uv, colour r = region, g = accent region,
// b = occlusion (how deep in the cockpit), 4 bones. The file carries the pack driver's LOD 0 vertex count: a file made
// from another people2.bytes is refused (its uvs would point at the wrong atlas) and the built arms stay.
// Read once (~280 KB) when the first DriverModel is built; nothing is kept here and nothing runs per frame.
using UnityEngine;

public static class DriverArms
{
    public sealed class Part { public Vector3[] pos, nrm; public Vector2[] uv; public Color32[] col; public BoneWeight[] bw; public int[] tri; }

    // false (and nothing out) when the file is missing, from another pack, or People's driver is not loaded
    public const int Near = 0, Far = 1, Wave = 2, HelmetNear = 3, HelmetFar = 4, Parts = 5;

    // parts: indexed as above (null: not in the file; Near and Far always are when this answers true)
    public static bool Read(out Vector3 gripInHand, out Matrix4x4[] bind, out Part[] parts)
    {
        gripInHand = Vector3.zero; bind = null; parts = null;
        try
        {
            if (!People.Ready || People.DriverVertexCount() <= 0) return false;
            var ta = Resources.Load<TextAsset>("People2/arms"); if (ta == null) return false;
            try
            {
                var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes));
                if (new string(r.ReadChars(4)) != "F2AR" || r.ReadInt32() != 1) return false;
                int packVerts = r.ReadInt32(); r.ReadInt32(); // (the pack driver's LOD 0 vertex count; its glove block start)
                if (packVerts != People.DriverVertexCount())
                {
                    Debug.LogWarning("DriverArms: arms.bytes was made from another people2.bytes (run Tools/Anim/cockpit_arms.py)");
                    return false;
                }
                gripInHand = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                bind = new Matrix4x4[DriverGeo.Bones];
                for (int b = 0; b < bind.Length; b++)
                {
                    var m = new Matrix4x4();
                    for (int k = 0; k < 16; k++) m[k / 4, k % 4] = r.ReadSingle();
                    bind[b] = m;
                }
                int n = r.ReadInt32(); if (n < 2) return false;
                var ps = new Part[Parts];
                for (int i = 0; i < n && i < Parts; i++) ps[i] = ReadPart(r);
                parts = ps;
                return true;
            }
            finally { Resources.UnloadAsset(ta); }
        }
        catch (System.Exception e) { Debug.LogWarning("DriverArms: " + e.Message); parts = null; return false; }
    }

    static Part ReadPart(System.IO.BinaryReader r)
    {
        int nv = r.ReadInt32(), nt = r.ReadInt32();
        var p = new Part { pos = new Vector3[nv], nrm = new Vector3[nv], uv = new Vector2[nv], col = new Color32[nv], bw = new BoneWeight[nv], tri = new int[nt * 3] };
        for (int i = 0; i < nv; i++) p.pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        for (int i = 0; i < nv; i++) p.nrm[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
        for (int i = 0; i < nv; i++) p.uv[i] = new Vector2(r.ReadUInt16() / 65535f, r.ReadUInt16() / 65535f);
        for (int i = 0; i < nv; i++) p.col[i] = new Color32(r.ReadByte(), 0, 0, 255);
        for (int i = 0; i < nv; i++) p.col[i].g = r.ReadByte();
        for (int i = 0; i < nv; i++) p.col[i].b = r.ReadByte();
        People.VisorCoords(p.pos, p.col);   // (the helmet's visor: its own coordinates for the design's mirror visor)
        var bi = r.ReadBytes(nv * 4); var bwt = r.ReadBytes(nv * 4);
        const float k = 1f / 255f;
        for (int i = 0; i < nv; i++)
            p.bw[i] = new BoneWeight { boneIndex0 = bi[i * 4], boneIndex1 = bi[i * 4 + 1], boneIndex2 = bi[i * 4 + 2], boneIndex3 = bi[i * 4 + 3],
                                       weight0 = bwt[i * 4] * k, weight1 = bwt[i * 4 + 1] * k, weight2 = bwt[i * 4 + 2] * k, weight3 = bwt[i * 4 + 3] * k };
        for (int i = 0; i < p.tri.Length; i++) p.tri[i] = r.ReadUInt16();
        return p;
    }
}
