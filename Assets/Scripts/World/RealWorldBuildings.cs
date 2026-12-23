// RealWorldBuildings.cs — the buildings: the look of their walls, roofs (flat, gabled, hipped, domes), the mapped stands. Part of RealWorld (partial class), moved out of RealWorld.cs as it was: no code changed (structure step 2, Docs/STRUCTURE.md).
using System.Collections.Generic;
using FormulaSim;
using UnityEngine;

public static partial class RealWorld
{
    // size of one tile of the material cells (m): across, up
    static float TileW(int c) => c == CTiles ? 2.5f : c == CFlatRoof ? 4f : c == CMetal ? 2.7f : c == CConcrete ? 4.6f : c == CCrowd ? 4f : c == CSoffit ? 2.4f : c == CBrick ? 2.8f : 3f;
    static float TileH(int c) => c == CCrowd ? 3.6f : c == CBrick ? 3.2f : TileW(c);
    // uv2: the cell, and an alternative cell for "share" of the bays (Baked.shader F2_ATLAS)
    static Vector2 CellUv(int c) => new Vector2(c, c + 0.05f);
    static Vector2 CellUv(int c, int alt, float share) => new Vector2(c, alt + 0.05f + 0.9f * share);
    static Color G(float k) => new Color(k, k, k, 1f);
    static void Buildings()
    {
        float near = NearTier; skyMB = null;
        for (int q = 0; q < selB.Count; q++)
        {
            float d = selBd[q];
            Building(selB[q], d < near ? 0 : d < (gfx <= 2 ? 650f : gfx == 3 ? 800f : 1050f) ? 1 : 2, d);
        }
        curTint = new Vector4(1f, 1f, 1f, 0f);
    }

    static float EstimateHeight(int kind, float area, float h)
    {
        switch (kind)
        {
            case 1: return area > 700f ? 12f + 9f * h : area > 250f ? 8f + 5f * h : 5.5f + 3f * h;
            case 2: return 8f + 8f * h;
            case 3: return 7f + 5f * h;
            case 4: return 10f + 6f * h;
            case 5: return 10f + 6f * h;
            case 6: return 12f + 8f * h;
            case 7: return 2.6f + 1.2f * h;
            case 8: return 18f + 20f * h;
            default: return area < 40f ? 3f + h : area < 250f ? 6f + 3f * h : 8f + 6f * h;
        }
    }
    static void Facade(int kind, float H, float area, float h, float h2, float h3)
    {
        // inside the circuit's grounds a "house" from the map is a team / paddock / media building: offices, or a hall
        if (fRace && (kind == 0 || kind == 1)) kind = area > 1200f && H <= 12f ? 3 : 2;
        fBw = 3f; fFh = 3.2f; fGfH = 3.4f; fPal = 0; fCap = 0.75f; fCornice = 0.28f;
        // upper floors of a home: green or brown shutters (persiane), or roller blinds (tapparelle) behind a stone surround
        Vector2 home;
        float shut = sty.house == 0 ? 0.8f : 0.62f;
        if (h < sty.brickShare) { home = CellUv(CBrickWin); fPal = 1; }
        else if (sty.modern) home = CellUv(CPanelWin, CFlats, 0.15f); // (plain sash windows in painted walls / siding)
        else if (h2 < shut * 0.6f) home = CellUv(CShutG, CShutGx, 0.3f);
        else if (h2 < shut) home = CellUv(CShutB, CShutBx, 0.3f);
        else home = CellUv(CBlind, CBlindx, 0.3f);
        Vector2 gfHome = sty.modern ? CellUv(CPanelWin, h3 < 0.5f ? GDoor : GGarage, 0.25f) : CellUv(GBarred, GDoor, 0.22f), gfShop = CellUv(GShop, GGarage, 0.25f);
        if (kind == 7 || kind == 0 && area < 40f)
        {
            fClass = 4; fPal = 2; fBw = 3f; fFh = fGfH = 3f;
            fUpC = fGfC = kind == 7 && area < 90f ? CellUv(GGarage) : CellUv(CShed);
            if (kind == 7 && area < 90f) { fPal = 0; fGfH = 2.8f; }
        }
        else if (kind == 3 || kind == 0 && area > 1500f && H <= 14f)
        {
            fClass = 3; fPal = 2; fBw = 6f; fFh = fGfH = 6f; fCap = 0.6f; fCornice = 0f;
            fUpC = CellUv(CIndustry); fGfC = CellUv(CIndustry, GLoading, 0.18f);
        }
        else if (kind == 4 && area < 900f)
        {
            // small club house / kiosk / pavilion: concrete panels with windows and a door or two, not a blank box
            fClass = 5; fPal = 2; fBw = fFh = fGfH = 4.6f; fCornice = 0f;
            fUpC = CellUv(CPanelWin, CConcrete, 0.35f); fGfC = CellUv(CPanelWin, GLobby, 0.25f);
        }
        else if (kind == 4)
        {
            // a big sports hall / stand block that is not built as a stand (far, or not a long rectangle): no more blank
            // precast box (gap list item 23): ribbed cladding with a strip window, or concrete panels with windows, over a
            // glazed / windowed ground floor. Same atlas cells as the offices and sheds (no new swatch, no cost)
            fClass = 3; fPal = 2; fBw = 4.6f; fFh = 4.6f; fGfH = 4.6f; fCap = 0.7f; fCornice = 0f;
            fUpC = h2 < 0.5f ? CellUv(CIndustry) : CellUv(CPanelWin); fGfC = CellUv(CPanelWin, GLobby, 0.35f);
        }
        else if (kind == 5 && sty.modern || kind == 8 && H <= 26f)
        {
            // modern civic block (school, hall, station) / a hotel by the circuit: concrete panels or ribbon windows over a lobby
            fClass = 2; fPal = 2; fFh = 3.6f; fGfH = 4.2f; fCornice = 0f; fCap = 0.8f;
            fUpC = h2 < 0.5f ? CellUv(CPanelWin) : CellUv(COffice); fGfC = CellUv(GLobby, CPanelWin, 0.4f);
        }
        else if (kind == 5 || kind == 6) { fClass = 6; fPal = 3; fFh = fGfH = 4f; fUpC = fGfC = CellUv(CStone); fCornice = 0.4f; fCap = 0.9f; }
        else if (kind == 8 && H > 26f) { fClass = 2; fPal = 2; fFh = 3.4f; fGfH = 4.2f; fUpC = CellUv(CTower); fGfC = CellUv(GLobby); fCornice = 0f; fCap = 0.9f; }
        else if (kind == 2 && (H > 11f || h > 0.5f || fRace))
        {
            fClass = 2; fPal = 2; fFh = 3.6f; fGfH = 4.2f; fCornice = 0.15f; fCap = 0.9f;
            fUpC = h2 < 0.5f ? CellUv(COffice) : CellUv(CPanelWin); fGfC = CellUv(GLobby, GShop, 0.3f);
        }
        else if (H > 14f)
        {
            fClass = 1; fUpC = h2 < 0.55f ? CellUv(CFlats) : CellUv(CBlind, CBlindx, 0.3f);
            if (h3 < 0.5f || kind == 2) { fGfC = gfShop; fGfH = 3.8f; } else fGfC = gfHome;
        }
        else
        {
            fClass = 0; fUpC = home; fGfC = gfHome;
            if (kind == 2 || h3 < 0.15f && area > 120f) { fGfC = gfShop; fGfH = 3.8f; }
            else if (h3 > 0.85f) fGfC = CellUv(GGarage, GBarred, 0.5f);
            if (fPal == 1) fGfC = CellUv(CBrickWin);
        }
    }
    // Lombardy palette (StyleFor) for plaster; brick and stone carry their own colour; greys for offices and sheds
    static Color WallColour(int b, int pal, float h)
    {
        Color c;
        int pick = (int)(h * 9973f);
        if (pal == 1) c = sty.brick[pick % sty.brick.Length];
        else if (pal == 2) c = sty.clean && (pick % 3) != 0 ? Color.Lerp(sty.walls[(pick / 3) % sty.walls.Length], Color.white, 0.35f) : Greys[pick % Greys.Length];
        else if (pal == 3) c = C(0.97f, 0.94f, 0.88f);
        else c = sty.walls[pick % sty.walls.Length];
        uint rgba = D.bRgba[b];
        if ((rgba >> 24) != 0 && pal != 1 && pal != 3)
        {
            var oc = new Color((rgba & 255) / 255f, ((rgba >> 8) & 255) / 255f, ((rgba >> 16) & 255) / 255f);
            float lum = 0.3f * oc.r + 0.59f * oc.g + 0.11f * oc.b;
            if (lum < 0.3f) oc = Color.Lerp(oc, Color.white, (0.3f - lum) / 0.7f);
            c = Color.Lerp(oc, c, sty.clean ? 0.75f : 0.35f); // (clean city: the palette leads; the data's colours ran drab)
        }
        float k = 0.93f + 0.1f * Hash(b, 77);
        return new Color(c.r * k, c.g * k, c.b * k, 1f);
    }
    static Vector4 Tint(Color c) => new Vector4(c.r, c.g, c.b, 0f);

    // a map building's height over its ground: the data's, or by its kind and size (Building; LandShadowPrint, its shadow)
    static float BuildingHeight(int b, float area)
    {
        int kind = D.bKind[b]; float H = D.bH[b];
        if (H <= 0.5f)
        {
            H = EstimateHeight(kind, area, Hash(b, 1));
            // mid-rise blocks among the houses (Thunder Hills: one height everywhere read as a model village)
            if (sty.tallShare > 0f && kind <= 2 && area > 150f && Hash(b, 5) > 1f - sty.tallShare) H *= 1.8f + 1.6f * Hash(b, 3);
        }
        else H = Mathf.Max(H, MinHeight(kind, area)); // (the ML heights run low: a two-storey house reads as a shed)
        return Mathf.Min(H, 400f);
    }

    static void Building(int b, int lod, float dist)
    {
        int n0 = D.bCnt[b], o = D.bOff[b];
        if (n0 > px.Length) { px = new float[n0]; pz = new float[n0]; ox = new float[n0]; oz = new float[n0]; }
        System.Array.Copy(D.bX, o, px, 0, n0); System.Array.Copy(D.bZ, o, pz, 0, n0);
        int n = WorldGeo.Clean(px, pz, n0); if (n < 3) return;
        n = WorldGeo.Simplify(px, pz, n, lod == 0 ? 0.25f : lod == 1 ? 0.7f : 1.8f, true);
        n = WorldGeo.Clean(px, pz, n); if (n < 3) return;
        float area = WorldGeo.Area(px, pz, n); if (area < 4f) return;
        WorldGeo.Obb(px, pz, n, out float ocx, out float ocz, out float ax, out float az, out float hl, out float hs, out float fill);
        if (lod == 2 && n > 8 && fill > 0.6f)
        {
            // far away: the footprint's rectangle
            float bx = -az, bz = ax;
            px[0] = ocx - ax * hl - bx * hs; pz[0] = ocz - az * hl - bz * hs;
            px[1] = ocx + ax * hl - bx * hs; pz[1] = ocz + az * hl - bz * hs;
            px[2] = ocx + ax * hl + bx * hs; pz[2] = ocz + az * hl + bz * hs;
            px[3] = ocx - ax * hl + bx * hs; pz[3] = ocz - az * hl + bz * hs;
            n = WorldGeo.Clean(px, pz, 4); if (n < 3) return; fill = 1f;
        }
        float h0 = Hash(b, 1), h1 = Hash(b, 2), h2 = Hash(b, 3), h3 = Hash(b, 4);
        int kind = D.bKind[b];
        float H = BuildingHeight(b, area);
        float minH = D.bMinH[b]; if (minH >= H - 1f) minH = 0f;
        float gmin = float.MaxValue, gmax = float.MinValue, cx = 0, cz = 0;
        for (int k = 0; k < n; k++) { float g = Ground(px[k], pz[k]); gmin = Mathf.Min(gmin, g); gmax = Mathf.Max(gmax, g); cx += px[k]; cz += pz[k]; }
        cx /= n; cz /= n;
        curTint = new Vector4(1f, 1f, 1f, 0f);
        standDetail = dist < 130f;
        if (kind == 4 && dist < 260f && lod < 2 && fill > 0.6f && hl >= 8f && hs >= 3.5f && Stand(b, ocx, ocz, ax, az, hl, hs, gmin, gmax)) return;
        if (kind == 4 && dist < 260f && lod < 2 && fill <= 0.6f && area > 400f && StandPieces(b, n, area)) return;
        fRace = KindAt(cx, cz, out _) == 11;
        float top = gmin + H;
        // near the track: a solid for the TV cameras (Trackside.Solids), the footprint's rectangle up to the roof
        if (dist < 160f) Trackside.AddSolid(new Vector3(ocx, 0f, ocz), new Vector3(ax, 0f, az), hl, hs, gmin - 1f, top + 2.5f, false);
        Facade(kind, H, area, h0, h2, h3);
        bool home = fClass <= 1 || fClass == 6;
        // roof shape: the data's, or a pitched roof on houses where the data has none (most houses in Europe)
        int roof = D.bRoof[b];
        bool rectish = fill > 0.72f && n <= 14;
        if (roof == 0 && rectish && area < 450f && H < 16f && minH <= 0f && (kind == 1 || kind == 0) && fClass == 0 && h1 < sty.pitched) roof = h2 < 0.45f ? 1 : 2;
        if ((roof == 1 || roof == 2 || roof == 4) && !rectish) roof = 5;
        if (roof == 3 && fill < 0.6f) roof = 5;
        bool metal = fClass == 3 || fClass == 4 && fGfC.x != GGarage;
        float roofH = roof == 1 ? hs * (metal ? 0.3f : 0.55f) : roof == 2 ? hs * 0.5f : roof == 4 ? hs * 0.7f : roof == 3 ? hs * 0.85f : 0f;
        roofH = Mathf.Min(roofH, (H - minH) * 0.5f);
        if (roof >= 1 && roof <= 4 && roofH < 0.6f) { roof = 5; roofH = 0f; }
        float eave = top - roofH;
        bool hasGf = minH <= 0.5f;
        float baseY = hasGf ? gmin : gmin + minH;
        // whole storeys: the eave snaps to the ground floor + n upper floors, so the window grid is regular
        int nUp = 0;
        if (hasGf && eave - gmin > fGfH)
        {
            nUp = Mathf.RoundToInt((eave - gmin - fGfH) / fFh);
            eave = gmin + fGfH + nUp * fFh; top = eave + roofH;
        }
        float foot = hasGf ? gmin - 0.7f - (gmax - gmin) : baseY; // walls reach into the slope
        Color wall = WallColour(b, fPal, h1);
        Color roofC = roof == 0 ? (sty.flats != null ? sty.flats[(int)(h2 * 7919f) % sty.flats.Length] : sty.flat) * (0.9f + 0.15f * h3) : roof == 3 ? (h2 < 0.5f ? C(0.42f, 0.58f, 0.52f) : C(0.55f, 0.56f, 0.58f))
                    : metal ? C(0.68f, 0.69f, 0.70f) * (0.88f + 0.16f * h1) : sty.tiles[(int)(h2 * 7919f) % sty.tiles.Length] * (0.92f + 0.12f * h1);
        roofC.a = 1f;
        var mb = dist > BuildingReach ? (skyMB ?? (skyMB = new MB())) : Buf(SBuild, Block(cx, cz), n * 40 + 160);
        trimOn = home && fPal != 1;
        Color ao = G(lod == 2 ? 1f : 0.72f);
        bool parapet = roof == 0 && lod < 2 && fClass != 4 && H > 4f;
        float cap = parapet ? fCap : 0f;
        float roofY = roof == 0 ? eave + (parapet ? cap - 0.1f : 0f) : top;
        var wallT = Tint(wall);
        Color light = Color.Lerp(wall, Color.white, 0.4f); var lightT = Tint(light);
        // offset outline for the cornice (mitred, so the corners close)
        float co = lod == 0 && parapet ? fCornice : 0f;
        if (co > 0f) Offset(n, co);
        for (int k = 0; k < n; k++)
        {
            int k2 = (k + 1) % n;
            float x0 = px[k], z0 = pz[k], x1 = px[k2], z1 = pz[k2], dx = x1 - x0, dz = z1 - z0, len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.05f) continue;
            var outw = new Vector3(dz / len, 0f, -dx / len); // right of the edge: outside of a counter-clockwise ring
            float bays = len < fBw * 0.7f ? 0f : Mathf.Max(1f, Mathf.Round(len / fBw));
            curTint = wallT;
            if (bays == 0f) Wall(mb, x0, z0, x1, z1, foot, eave, outw, len / 3f, gmin, 3f, CellUv(fPal == 1 ? CBrick : CPlaster), ao, Grey1, false);
            else if (lod == 0 && nUp > 0)
            {
                Wall(mb, x0, z0, x1, z1, foot, gmin + fGfH, outw, bays, gmin, fGfH, fGfC, ao, Grey1, trimOn);
                Wall(mb, x0, z0, x1, z1, gmin + fGfH, eave, outw, bays, gmin + fGfH, fFh, fUpC, Grey1, Grey1, trimOn);
            }
            else if (hasGf && nUp == 0) Wall(mb, x0, z0, x1, z1, foot, eave, outw, bays, gmin, fGfH, fGfC, ao, Grey1, trimOn);
            else
            {
                float org = eave - Mathf.Max(1, Mathf.RoundToInt((eave - baseY) / fFh)) * fFh; // grid aligned with the eave
                Wall(mb, x0, z0, x1, z1, foot, eave, outw, bays, org, fFh, fUpC, hasGf ? ao : Grey1, Grey1, trimOn);
            }
            if (parapet)
            {
                curTint = fClass == 3 ? wallT : lightT;
                int pc = fClass == 2 || fClass == 3 ? CConcrete : CPlaster;
                if (co > 0f)
                {
                    // projecting cornice: soffit (in shade under it) and the band up to the parapet's top
                    Vector3 a0 = new Vector3(x0, eave, z0), a1 = new Vector3(x1, eave, z1), b0 = new Vector3(ox[k], eave, oz[k]), b1 = new Vector3(ox[k2], eave, oz[k2]);
                    float lu = len / TileW(pc);
                    Quad(mb, a0, a1, b1, b0, Vector3.down, new Vector2(0, 0), new Vector2(lu, 0), new Vector2(lu, 0.08f), new Vector2(0, 0.08f), CellUv(pc), G(0.8f), G(0.8f), G(0.8f), G(0.8f));
                    float cv = (cap) / TileH(pc);
                    Quad(mb, b0, b1, b1 + Vector3.up * cap, b0 + Vector3.up * cap, outw, new Vector2(0, 0), new Vector2(lu, 0), new Vector2(lu, cv), new Vector2(0, cv), CellUv(pc), Grey1, Grey1, Grey1, Grey1);
                }
                else Wall(mb, x0, z0, x1, z1, eave, eave + cap, outw, len / TileW(pc), eave, TileH(pc), CellUv(pc), Grey1, Grey1, false);
            }
        }
        curTint = new Vector4(1f, 1f, 1f, 0f);
        float bx2 = -az, bz2 = ax; // short axis of the rectangle
        var A = new Vector3(ax, 0f, az); var Bv = new Vector3(bx2, 0f, bz2); var cen = new Vector3(ocx, 0f, ocz);
        float ov = lod == 0 ? (metal ? 0.35f : 0.6f) : lod == 1 ? 0.4f : 0f;
        int roofCell = metal ? CMetal : CTiles;
        bool extras = lod == 0 && gfx >= 2;
        switch (roof)
        {
            case 1:
                Gabled(mb, cen, A, Bv, hl, hs, eave, top, ov, roofC, roofCell, wall, fPal == 1 ? CBrick : CPlaster, gmin, lod == 0);
                if (extras && metal) Skylights(mb, cen, A, Bv, hl, hs, eave, top, b);
                break;
            case 2: Hipped(mb, cen, A, Bv, hl, hs, eave, top, ov, roofC, roofCell, lod == 0); break;
            case 4: Hipped(mb, cen, A, Bv, hs, hs, eave, top, ov, roofC, roofCell, lod == 0, hl); break;
            case 3: FlatRoof(mb, n, eave, roofC, CFlatRoof); Dome(mb, cen, A, Bv, hl * 0.97f, hs * 0.97f, eave, roofH, roofC); break;
            default:
                FlatRoof(mb, n, roofY, roofC, roof == 0 ? (fClass == 3 || fClass == 4 ? CMetal : CFlatRoof) : CTiles);
                if (extras && roof == 0 && rectish && fill > 0.75f && hl > 3f && hs > 2.5f)
                {
                    if (fClass == 3 && area > 300f) Skylights(mb, cen, A, Bv, hl, hs, roofY, roofY, b);
                    else if (fClass != 4 && fClass != 5 && area > 90f) Units(mb, cen, A, Bv, hl, hs, roofY, b, fClass == 1 && H > 14f ? wall : default);
                }
                break;
        }
        curTint = new Vector4(1f, 1f, 1f, 0f);
    }

    // the footprint pushed out by d (mitred corners, capped at sharp ones) into ox / oz
    static void Offset(int n, float d)
    {
        for (int k = 0; k < n; k++)
        {
            int kp = (k + n - 1) % n, kn = (k + 1) % n;
            float ex = px[k] - px[kp], ez = pz[k] - pz[kp], fx = px[kn] - px[k], fz = pz[kn] - pz[k];
            float le = Mathf.Max(1e-4f, Mathf.Sqrt(ex * ex + ez * ez)), lf = Mathf.Max(1e-4f, Mathf.Sqrt(fx * fx + fz * fz));
            float n0x = ez / le, n0z = -ex / le, n1x = fz / lf, n1z = -fx / lf;
            float k1 = Mathf.Max(0.35f, 1f + n0x * n1x + n0z * n1z);
            ox[k] = px[k] + (n0x + n1x) / k1 * d; oz[k] = pz[k] + (n0z + n1z) / k1 * d;
        }
    }

    // a box on a roof: four sides and a lid (rooftop units, stair and lift housings)
    static void Box(MB b, Vector3 c, Vector3 A, Vector3 Bv, float ha, float hb, float y0, float y1, int side, Color col, Vector4 tint)
    {
        var up = Vector3.up; var prev = curTint; curTint = tint;
        Vector3 p0 = c - A * ha - Bv * hb, p1 = c + A * ha - Bv * hb, p2 = c + A * ha + Bv * hb, p3 = c - A * ha + Bv * hb;
        Vector3[] q = { p0, p1, p2, p3 }; Vector3[] nrm = { -Bv, A, Bv, -A };
        var cu = CellUv(side); float tv = side == CUnit ? 1f : (y1 - y0) / TileH(side);
        for (int s = 0; s < 4; s++)
        {
            Vector3 a = q[s], e = q[(s + 1) % 4]; float tu = side == CUnit ? 1f : (a - e).magnitude / TileW(side);
            Quad(b, a + up * y0, e + up * y0, e + up * y1, a + up * y1, nrm[s], new Vector2(0, 0), new Vector2(tu, 0), new Vector2(tu, tv), new Vector2(0, tv), cu, col * 0.85f, col * 0.85f, col, col);
        }
        Quad(b, p0 + up * y1, p1 + up * y1, p2 + up * y1, p3 + up * y1, up, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), CellUv(CFlatRoof), col, col, col, col);
        curTint = prev;
    }
    // rooftop clutter on a flat roof: air-conditioning units, a lift / stair housing on blocks of flats
    static void Units(MB b, Vector3 c, Vector3 A, Vector3 Bv, float hl, float hs, float y, int id, Color housing)
    {
        var white = new Vector4(1f, 1f, 1f, 0f);
        if (housing.a > 0f && hl > 5f && hs > 4f)
        {
            float f = Hash(id, 21) - 0.5f;
            Box(b, c + A * (f * (hl - 3f)), A, Bv, 1.6f, 1.8f, y, y + 2.7f, CPlaster, Grey1, Tint(Color.Lerp(housing, Color.white, 0.2f)));
        }
        int count = 1 + (int)(Hash(id, 22) * Mathf.Clamp(hl * hs / 40f, 1f, 3f));
        for (int u = 0; u < count; u++)
        {
            float fa = (Hash(id, 30 + u) - 0.5f) * 2f * (hl - 1.6f), fb = (Hash(id, 40 + u) - 0.5f) * 2f * (hs - 1.4f);
            bool big = Hash(id, 50 + u) < 0.35f && hl > 6f;
            float ha = big ? 1.4f : 0.6f, hb = big ? 0.9f : 0.45f, hh = big ? 1.5f : 1.0f;
            Box(b, c + A * fa + Bv * fb, A, Bv, ha, hb, y, y + hh, CUnit, G(0.95f), white);
        }
    }
    // skylight strips on an industrial roof: across a flat roof, or patches up both slopes of a pitched one
    static void Skylights(MB b, Vector3 c, Vector3 A, Vector3 Bv, float hl, float hs, float eave, float top, int id)
    {
        var up = Vector3.up; var cu = CellUv(CSkylight); var w = G(1f);
        int cnt = Mathf.Clamp((int)(hl / 7f), 1, 6);
        for (int s = 0; s < cnt; s++)
        {
            float a = -hl + (s + 0.5f) * 2f * hl / cnt, wa = 0.8f;
            if (top <= eave + 0.01f)
            {
                float lb = hs * 0.75f, y = eave + 0.12f;
                Quad(b, c + A * (a - wa) - Bv * lb + up * y, c + A * (a + wa) - Bv * lb + up * y, c + A * (a + wa) + Bv * lb + up * y, c + A * (a - wa) + Bv * lb + up * y, up,
                     new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, lb * 2f / 3f), new Vector2(0, lb * 2f / 3f), cu, w, w, w, w);
                continue;
            }
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var nrm = (Bv * (sd * (top - eave)) + up * hs).normalized * 0.06f;
                Vector3 lo = c + Bv * (sd * hs * 0.8f) + up * (eave + (top - eave) * 0.2f) + nrm, hi = c + Bv * (sd * hs * 0.15f) + up * (eave + (top - eave) * 0.85f) + nrm;
                float tv = (hi - lo).magnitude / 3f;
                Quad(b, lo + A * (a - wa), lo + A * (a + wa), hi + A * (a + wa), hi + A * (a - wa), Bv * sd + up,
                     new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, tv), new Vector2(0, tv), cu, w, w, w, w);
            }
        }
    }

    // lowest believable height of a mapped building of this kind and footprint (m)
    static float MinHeight(int kind, float area)
    {
        switch (kind)
        {
            case 1: case 8: return area > 150f ? 6.2f : area > 60f ? 4.5f : 3f;
            case 2: case 3: return area > 400f ? 7f : 4.5f;
            case 4: return 8f;
            case 5: case 6: return 7f;
            case 7: return 2.4f;
            default: return area > 300f ? 5.5f : 3f;
        }
    }

    // direction from (x, z) to the nearest centreline point within lim (false if none)
    static bool TrackDir(float x, float z, float lim, out Vector3 dir)
    {
        dir = Vector3.zero;
        int r = Mathf.CeilToInt(lim / TBK), ci = Mathf.FloorToInt(x / TBK), cj = Mathf.FloorToInt(z / TBK);
        float best = lim * lim; bool found = false;
        for (int dj = -r; dj <= r; dj++) for (int di = -r; di <= r; di++)
        {
            if (!tbk.TryGetValue(Key(ci + di, cj + dj), out var l)) continue;
            for (int q = 0; q < l.Count; q += 2)
            {
                var p = trk.pts[l[q]]; float dx = (float)p.x - x, dz = (float)p.y - z, d2 = dx * dx + dz * dz;
                if (d2 < best) { best = d2; dir = new Vector3(dx, 0f, dz); found = true; }
            }
        }
        if (found) dir.Normalize();
        return found;
    }
    static bool Stand(int b, float ocx, float ocz, float ax, float az, float hl, float hs, float gmin, float gmax)
    {
        if (!TrackDir(ocx, ocz, 300f, out var toT)) return false;
        Vector3 A = new Vector3(ax, 0f, az), F = new Vector3(-az, 0f, ax);
        float f = Vector3.Dot(F, toT); if (Mathf.Abs(f) < 0.55f) return false; // the track is off an end
        if (f < 0) F = -F;
        Vector3 up = Vector3.up, cen = new Vector3(ocx, 0f, ocz);
        // each stand its own rake and roof height (a row of identical wedges read as blocks from a distance)
        float depth = 2f * hs, frontY = gmin + 2.6f, rise = Mathf.Min(depth * (0.42f + 0.16f * Hash(b, 79)), 22f), topY = frontY + rise, roofY = topY + 2.9f + 1.6f * Hash(b, 80);
        float foot = gmin - 0.7f - (gmax - gmin);
        Vector3 FL = cen + F * hs - A * hl, FR = cen + F * hs + A * hl, BL = cen - F * hs - A * hl, BR = cen - F * hs + A * hl;
        Trackside.AddSolid(cen, A, hl + 0.8f, hs + 1.2f, gmin - 1f, roofY + 3.5f, false); // (roof flags, floodlights)
        var mb = Buf(SBuild, Block(ocx, ocz), 220 + 28 * (Mathf.RoundToInt(2f * hl / 9f) + 3));
        Color conc = C(0.68f, 0.68f, 0.66f), dark = C(0.53f, 0.53f, 0.52f), white = C(0.75f, 0.75f, 0.74f); // (was 0.80 / 0.62 / 1.0: stands blew out to white in the sun)
        float k = 0.95f + 0.1f * Hash(b, 77); conc *= k; conc.a = 1f; dark.a = 1f;
        var cc = CellUv(CConcrete); var pl = CellUv(CPlaster); float bw = TileW(CConcrete), fh = TileH(CConcrete);
        float bays = Mathf.Max(1f, Mathf.Round(2f * hl / bw));
        // front wall up to the first row, back wall (outside and the part above the top row)
        Wall(mb, FL.x, FL.z, FR.x, FR.z, foot, frontY, F, bays, gmin, fh, cc, dark, conc);
        Wall(mb, BR.x, BR.z, BL.x, BL.z, foot, roofY + 0.3f, -F, bays, gmin, fh, cc, dark, conc);
        // inside, above the top row: the glazed fronts of the boxes and the press room under the roof
        Wall(mb, BL.x, BL.z, BR.x, BR.z, topY, roofY, F, Mathf.Max(1f, Mathf.Round(2f * hl / 3.4f)), topY, roofY - topY, CellUv(COffice), white, white);
        // raked seating: one tile = 4 rows (3.6 m of slope) x 4 m
        float slope = Mathf.Sqrt(depth * depth + rise * rise) / TileH(CCrowd), across = 2f * hl / TileW(CCrowd);
        Vector3 rakeN = (F * rise / depth + up).normalized;
        // the rake in tiers (vertices for the bake to put the roof's shadow on, and colour bands): seat colours alternate
        // tier by tier in this stand's two seat colours, and the rows under the roof go darker towards the back (the
        // roof's shade and the closed back: strong AO that reads at 300 m)
        Color[,] seatPair = { { C(1.00f, 0.86f, 0.80f), C(0.82f, 0.86f, 1.00f) }, { C(0.92f, 0.98f, 0.86f), C(1.00f, 0.96f, 0.84f) },
                              { C(1.00f, 0.84f, 0.84f), C(0.94f, 0.94f, 0.96f) }, { C(0.84f, 0.90f, 1.02f), C(1.00f, 0.95f, 0.88f) } };
        int sp = (int)(Hash(b, 81) * 3.999f);
        float rakeLen = Mathf.Sqrt(depth * depth + rise * rise);
        int tiers = Mathf.Clamp(Mathf.RoundToInt(rakeLen / 4.5f), 3, 8);
        Color TierCol(int tq, float u)
        {
            float shade = Mathf.Lerp(1f, 0.5f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 1f, u)));
            Color sc = seatPair[sp, tq & 1] * shade; sc.a = 1f; return sc;
        }
        for (int tq = 0; tq < tiers; tq++)
        {
            float u0 = (float)tq / tiers, u1 = (float)(tq + 1) / tiers;
            Vector3 a0 = Vector3.Lerp(FL, BL, u0) + up * (frontY + rise * u0), b0 = Vector3.Lerp(FR, BR, u0) + up * (frontY + rise * u0);
            Vector3 a1 = Vector3.Lerp(FL, BL, u1) + up * (frontY + rise * u1), b1 = Vector3.Lerp(FR, BR, u1) + up * (frontY + rise * u1);
            Color c0 = TierCol(tq, u0), c1 = TierCol(tq, u1);
            Quad(mb, a0, b0, b1, a1, rakeN, new Vector2(0, slope * u0), new Vector2(across, slope * u0), new Vector2(across, slope * u1), new Vector2(0, slope * u1),
                 CellUv(CCrowd), c0, c0, c1, c1);
        }
        // stair aisles up the rake every ~9 m (bare concrete between the seat blocks), a dark vomitory mouth on every
        // other one, and a white rail along the front: the seating reads as blocks of people, not one noisy slab
        Vector2 flat = new Vector2(0.5f, 0.5f);
        int aisles = Mathf.Max(2, Mathf.RoundToInt(2f * hl / 9f)); float slopeLen = Mathf.Sqrt(depth * depth + rise * rise);
        Color step = C(0.74f, 0.74f, 0.72f), mouth = C(0.10f, 0.10f, 0.11f), rail = C(0.70f, 0.70f, 0.69f);
        Vector3 upRake = (BL - FL + up * (topY - frontY)) / slopeLen; // unit vector up the slope
        for (int q = 0; q <= aisles; q++)
        {
            float a = -hl + 2f * hl * q / aisles, hwA = q == 0 || q == aisles ? 0.35f : 0.6f;
            a = Mathf.Clamp(a, -hl + hwA, hl - hwA);
            Vector3 f0 = cen + F * hs + A * a + up * frontY + rakeN * 0.07f;
            Quad(mb, f0 - A * hwA, f0 + A * hwA, f0 + A * hwA + upRake * slopeLen, f0 - A * hwA + upRake * slopeLen, rakeN,
                 new Vector2(0, 0), new Vector2(0.25f, 0), new Vector2(0.25f, slopeLen / fh), new Vector2(0, slopeLen / fh), cc, step, step, step, step);
            if (q > 0 && q < aisles && (q & 1) == 1 && slopeLen > 9f)
            {
                Vector3 v0 = f0 + rakeN * 0.04f + upRake * (slopeLen * 0.36f);
                Quad(mb, v0 - A * 1.5f, v0 + A * 1.5f, v0 + A * 1.5f + upRake * 2.6f, v0 - A * 1.5f + upRake * 2.6f, rakeN, flat, flat, flat, flat, pl, mouth, mouth, mouth, mouth);
                Quad(mb, v0 - A * 1.7f + upRake * 2.6f, v0 + A * 1.7f + upRake * 2.6f, v0 + A * 1.7f + upRake * 3.0f, v0 - A * 1.7f + upRake * 3.0f, rakeN, flat, flat, flat, flat, pl, rail, rail, rail, rail);
            }
        }
        Quad(mb, FL + F * 0.06f + up * (frontY - 0.1f), FR + F * 0.06f + up * (frontY - 0.1f), FR + F * 0.06f + up * (frontY + 0.55f), FL + F * 0.06f + up * (frontY + 0.55f), F, flat, flat, flat, flat, pl, rail, rail, rail, rail);
        // a cross gangway about 40 % up the rake (a long horizontal concrete band with a dark riser and a white rail): the
        // structure that splits a big stand into a lower and an upper tier
        if (rakeLen > 13f)
        {
            float gu0 = 0.4f, gu1 = 0.4f + 1.5f / rakeLen;
            Vector3 g0 = Vector3.Lerp(FL, BL, gu0) + up * (frontY + rise * gu0) + rakeN * 0.09f, g1 = Vector3.Lerp(FL, BL, gu1) + up * (frontY + rise * gu1) + rakeN * 0.09f;
            Vector3 wA = A * (2f * hl);
            Quad(mb, g0 - rakeN * 0.5f, g0 - rakeN * 0.5f + wA, g0 + wA, g0, F, flat, flat, flat, flat, pl, mouth, mouth, mouth, mouth);
            Quad(mb, g0, g0 + wA, g1 + wA, g1, rakeN, new Vector2(0, 0), new Vector2(2f * hl / bw, 0), new Vector2(2f * hl / bw, 0.3f), new Vector2(0, 0.3f), cc, step, step, step, step);
            Quad(mb, g0 + F * 0.05f + up * 0.55f, g0 + F * 0.05f + up * 0.55f + wA, g0 + F * 0.05f + up * 1.0f + wA, g0 + F * 0.05f + up * 1.0f, F, flat, flat, flat, flat, pl, rail, rail, rail, rail);
        }
        // ends: the space under the rake closed with ribbed steel in the stand's own colour (no white wedge up to the roof:
        // above the rake the end is open), a white raker beam along the slope
        Color[] liv = { C(0.44f, 0.54f, 0.72f), C(0.42f, 0.58f, 0.48f), C(0.66f, 0.68f, 0.72f), C(0.72f, 0.50f, 0.44f) };
        Color clad = liv[(int)(Hash(b, 78) * 3.999f)]; clad.a = 1f; Color cladLo = clad * 0.8f; cladLo.a = 1f;
        float tw = TileW(CMetal);
        for (int e = -1; e <= 1; e += 2)
        {
            Vector3 fe = e < 0 ? FL : FR, be = e < 0 ? BL : BR;
            Quad(mb, fe + up * foot, be + up * foot, be + up * topY, fe + up * frontY, A * e,
                 new Vector2(0, 0), new Vector2(depth / tw, 0), new Vector2(depth / tw, (topY - foot) / tw), new Vector2(0, (frontY - foot) / tw), CellUv(CMetal), cladLo, cladLo, clad, clad);
            Vector3 o = A * (e * 0.07f);
            Quad(mb, fe + o + up * (frontY - 0.5f), be + o + up * (topY - 0.5f), be + o + up * (topY + 0.05f), fe + o + up * (frontY + 0.05f), A * e, flat, flat, flat, flat, pl, rail, rail, rail, rail);
            // the back wall's return above the rake (a slim pier up to the roof)
            Quad(mb, be + up * topY, be + F * 1.2f + up * (topY + 1.2f * rise / depth), be + F * 1.2f + up * (roofY + 0.3f), be + up * (roofY + 0.3f), A * e, flat, flat, flat, flat, pl, conc, conc, conc, conc);
        }
        // cantilever roof over the back three quarters, rising a little towards the track: metal sheets, a deep white
        // fascia, tapered steel beams under it every ~9 m
        Vector3 rf = F * (hs - depth * 0.78f), lift = up * 0.8f, ov = A * 0.5f;
        Vector3 r0 = BL - ov + up * (roofY + 0.3f), r1 = BR + ov + up * (roofY + 0.3f), r2 = cen + rf + A * hl + ov + up * (roofY + 0.3f) + lift, r3 = cen + rf - A * hl - ov + up * (roofY + 0.3f) + lift;
        Color[] roofs = { C(0.80f, 0.82f, 0.85f), C(0.62f, 0.64f, 0.67f), C(0.70f, 0.74f, 0.71f), C(0.74f, 0.70f, 0.66f) };
        Color roofC = roofs[(int)(Hash(b, 82) * 3.999f)]; roofC.a = 1f; Color under = C(0.32f, 0.32f, 0.34f); under.a = 1f;
        float ru = 2f * hl / TileW(CMetal), rv = depth * 0.78f / TileW(CMetal);
        Quad(mb, r0, r1, r2, r3, up, new Vector2(0, 0), new Vector2(ru, 0), new Vector2(ru, rv), new Vector2(0, rv), CellUv(CMetal), roofC, roofC, roofC, roofC);
        Quad(mb, r0 - up * 0.35f, r1 - up * 0.35f, r2 - up * 0.35f, r3 - up * 0.35f, -up, flat, flat, flat, flat, pl, under, under, under, under);
        Quad(mb, r3 - up * 1.0f, r2 - up * 1.0f, r2, r3, F, flat, flat, flat, flat, pl, rail, rail, rail, rail);
        Quad(mb, r3 - up * 1.0f, r2 - up * 1.0f, r2 - F * 0.5f - up * 0.35f, r3 - F * 0.5f - up * 0.35f, -up, flat, flat, flat, flat, pl, under, under, under, under);
        Color beam = C(0.86f, 0.87f, 0.88f), beamLo = C(0.6f, 0.61f, 0.63f);
        // a lattice truss along the roof's front edge, under the fascia (top and bottom chords, diagonals every ~3 m): the
        // steelwork reads against the dark shade under the roof from far down the straight
        {
            Vector3 tA = r3 - up * 1.0f + F * 0.02f, tB = r2 - up * 1.0f + F * 0.02f; const float td = 1.5f, tw2 = 0.12f;
            Quad(mb, tA - up * 0.16f, tB - up * 0.16f, tB, tA, F, flat, flat, flat, flat, pl, beam, beam, beam, beam);
            Quad(mb, tA - up * td, tB - up * td, tB - up * (td - 0.16f), tA - up * (td - 0.16f), F, flat, flat, flat, flat, pl, beamLo, beamLo, beam, beam);
            int nd = Mathf.Max(2, Mathf.RoundToInt((tB - tA).magnitude / 3f));
            if (!standDetail) nd = 0; // (past ~130 m the diagonals are sub-pixel: the chords alone read as the truss)
            for (int q = 0; q < nd; q++)
            {
                Vector3 p0 = Vector3.Lerp(tA, tB, (float)q / nd), p1 = Vector3.Lerp(tA, tB, (float)(q + 1) / nd);
                Vector3 top = (q & 1) == 0 ? p0 : p1, bot = ((q & 1) == 0 ? p1 : p0) - up * td, side = A * tw2;
                Quad(mb, bot - side, bot + side, top + side, top - side, F, flat, flat, flat, flat, pl, beamLo, beamLo, beam, beam);
            }
        }
        // slim columns from the rake up to the truss on every other aisle (vertical rhythm along the stand; near ones only)
        for (int q = 1; q < aisles && standDetail; q += 2)
        {
            float a = -hl + 2f * hl * q / aisles;
            float uc = 0.22f;
            Vector3 cb = Vector3.Lerp(FL, BL, uc) + A * a + up * (frontY + rise * uc), ct = cen + rf + A * a + up * (roofY + 0.3f - 2.5f) + lift * 0.9f;
            ct = new Vector3(cb.x, ct.y, cb.z);
            Vector3 hc = A * 0.14f;
            Quad(mb, cb - hc, cb + hc, ct + hc, ct - hc, F, flat, flat, flat, flat, pl, beamLo, beamLo, beam, beam);
            Quad(mb, cb + hc, cb + hc - F * 0.28f, ct + hc - F * 0.28f, ct + hc, A, flat, flat, flat, flat, pl, beamLo, beamLo, beamLo, beamLo);
            Quad(mb, cb - hc - F * 0.28f, cb - hc, ct - hc, ct - hc - F * 0.28f, -A, flat, flat, flat, flat, pl, beamLo, beamLo, beamLo, beamLo);
        }
        for (int q = 0; q <= aisles; q++)
        {
            float a = Mathf.Clamp(-hl + 2f * hl * q / aisles, -hl + 0.3f, hl - 0.3f);
            Vector3 bt = cen - F * hs + A * a + up * (roofY - 0.05f), ft = cen + rf - F * 0.6f + A * a + up * (roofY - 0.05f) + lift * 0.96f;
            Vector3 bb = bt - up * 1.7f, fb = ft - up * 0.3f, hb = A * 0.16f;
            Quad(mb, bb + hb, fb + hb, ft + hb, bt + hb, A, flat, flat, flat, flat, pl, beamLo, beam, beam, beam);
            Quad(mb, bb - hb, fb - hb, ft - hb, bt - hb, -A, flat, flat, flat, flat, pl, beamLo, beam, beam, beam);
            Quad(mb, bb - hb, bb + hb, fb + hb, fb - hb, -up, flat, flat, flat, flat, pl, beamLo, beamLo, beamLo, beamLo);
        }
        return true;
    }
    static bool StandPieces(int b, int n, float area)
    {
        if (faceT.Length < n) faceT = new bool[px.Length];
        int nf = 0;
        for (int k = 0; k < n; k++)
        {
            int k2 = (k + 1) % n; float dx = px[k2] - px[k], dz = pz[k2] - pz[k], len = Mathf.Sqrt(dx * dx + dz * dz);
            faceT[k] = false; if (len < 0.5f) continue;
            float mx = (px[k] + px[k2]) * 0.5f, mz = (pz[k] + pz[k2]) * 0.5f;
            if (TrackDir(mx, mz, 160f, out var toT) && (dz * toT.x - dx * toT.z) / len > 0.45f) { faceT[k] = true; nf++; }
        }
        if (nf == 0 || nf == n) return false;
        // the longest circular run of facing edges
        int bestS = -1, bestN = 0; float bestL = 0f;
        for (int k = 0; k < n; k++)
        {
            if (!faceT[k] || faceT[(k + n - 1) % n]) continue;
            float L = 0f; int m = 0;
            while (m < n && faceT[(k + m) % n]) { int e = (k + m) % n, e2 = (e + 1) % n; L += Mathf.Sqrt((px[e2] - px[e]) * (px[e2] - px[e]) + (pz[e2] - pz[e]) * (pz[e2] - pz[e])); m++; }
            if (L > bestL) { bestL = L; bestS = k; bestN = m; }
        }
        if (bestS < 0 || bestL < 24f) return false;
        float depth = Mathf.Clamp(area / bestL, 7f, 28f), hs = depth * 0.5f;
        int built = 0, q = 0;
        while (q < bestN)
        {
            // one chord: edges while it stays under ~30 m and within ~22 degrees of its first edge
            int s0 = (bestS + q) % n; float sx = px[s0], sz = pz[s0];
            int e1 = (s0 + 1) % n; float dx0 = px[e1] - sx, dz0 = pz[e1] - sz, l0 = Mathf.Max(1e-3f, Mathf.Sqrt(dx0 * dx0 + dz0 * dz0));
            float ex = px[e1], ez = pz[e1]; q++;
            while (q < bestN)
            {
                int e = (bestS + q) % n, e2 = (e + 1) % n;
                float dx = px[e2] - px[e], dz = pz[e2] - pz[e], l = Mathf.Max(1e-3f, Mathf.Sqrt(dx * dx + dz * dz));
                float cl = Mathf.Sqrt((px[e2] - sx) * (px[e2] - sx) + (pz[e2] - sz) * (pz[e2] - sz));
                if (cl > 30f || (dx * dx0 + dz * dz0) / (l * l0) < 0.93f) break;
                ex = px[e2]; ez = pz[e2]; q++;
            }
            float cx = ex - sx, cz = ez - sz, clen = Mathf.Sqrt(cx * cx + cz * cz);
            if (clen < 9f) continue;
            float ax = cx / clen, az = cz / clen;
            Vector3 F = new Vector3(az, 0f, -ax); // out of the ring (to the track)
            float ocx = (sx + ex) * 0.5f - F.x * hs, ocz = (sz + ez) * 0.5f - F.z * hs, hl = clen * 0.5f + 0.6f;
            float gmin = float.MaxValue, gmax = float.MinValue;
            for (int c = 0; c < 4; c++)
            {
                float u = (c & 1) == 0 ? -hl : hl, v = c < 2 ? -hs : hs;
                float g = Ground(ocx + ax * u + F.x * v, ocz + az * u + F.z * v); gmin = Mathf.Min(gmin, g); gmax = Mathf.Max(gmax, g);
            }
            if (Stand(b, ocx, ocz, ax, az, hl, hs, gmin, gmax)) built++;
        }
        return built > 0;
    }

    // one wall quad from height y0 to y1 along an edge; uv in tiles (bays across, storeys of fh up from "org");
    // trim: lighter corner strips at both ends (the shader reads the wall's length in tiles from uv3.w)
    static void Wall(MB b, float x0, float z0, float x1, float z1, float y0, float y1, Vector3 outw, float bays, float org, float fh, Vector2 cell, Color c0, Color c1, bool trim = false)
    {
        if (y1 <= y0) return;
        Vector3 p0 = new Vector3(x0, y0, z0), p1 = new Vector3(x1, y0, z1), p2 = new Vector3(x1, y1, z1), p3 = new Vector3(x0, y1, z0);
        float v0 = bays > 0 ? (y0 - org) / fh : 0.5f, v1 = bays > 0 ? (y1 - org) / fh : 0.5f, u1 = bays > 0 ? bays : 0.5f, ua = bays > 0 ? 0f : 0.5f;
        float w = curTint.w; curTint.w = trim && bays > 0 ? bays : 0f;
        Quad(b, p0, p1, p2, p3, outw, new Vector2(ua, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(ua, v1), cell, c0, c0, c1, c1);
        curTint.w = w;
    }
    // quad wound so its face points along "outward"
    static void Quad(MB b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward, Vector2 t0, Vector2 t1, Vector2 t2, Vector2 t3, Vector2 cell, Color c0, Color c1, Color c2, Color c3)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0)
        {
            var tp = p1; p1 = p3; p3 = tp; var tu = t1; t1 = t3; t3 = tu; var tc = c1; c1 = c3; c3 = tc;
        }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2); b.v.Add(p3);
        b.uv.Add(t0); b.uv.Add(t1); b.uv.Add(t2); b.uv.Add(t3);
        for (int k = 0; k < 4; k++) { b.uv2.Add(cell); b.t4.Add(curTint); }
        b.col.Add(c0); b.col.Add(c1); b.col.Add(c2); b.col.Add(c3);
        b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2); b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
    }
    static void Tri(MB b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 outward, Vector2 t0, Vector2 t1, Vector2 t2, Vector2 cell, Color c)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0) { var tp = p1; p1 = p2; p2 = tp; var tu = t1; t1 = t2; t2 = tu; }
        int i = b.v.Count;
        b.v.Add(p0); b.v.Add(p1); b.v.Add(p2);
        b.uv.Add(t0); b.uv.Add(t1); b.uv.Add(t2);
        for (int k = 0; k < 3; k++) { b.uv2.Add(cell); b.col.Add(c); b.t4.Add(curTint); }
        b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2);
    }
    // flat roof over the (cleaned, counter-clockwise) footprint in px / pz
    static void FlatRoof(MB b, int n, float y, Color c, int cell)
    {
        roofTri.Clear();
        WorldGeo.Triangulate(px, pz, n, roofTri);
        int start = b.v.Count; var cu = CellUv(cell); float s = 1f / TileW(cell);
        for (int k = 0; k < n; k++) { b.v.Add(new Vector3(px[k], y, pz[k])); b.uv.Add(new Vector2(px[k] * s, pz[k] * s)); b.uv2.Add(cu); b.col.Add(c); b.t4.Add(curTint); }
        for (int k = 0; k + 2 < roofTri.Count; k += 3) { b.tri.Add(start + roofTri[k]); b.tri.Add(start + roofTri[k + 2]); b.tri.Add(start + roofTri[k + 1]); }
    }
    static void SoffitQuad(MB b, Vector3 e0, Vector3 e1, Vector3 r1, Vector3 r0, Vector3 faceUp)
    {
        var d = Vector3.down * RoofThick; float lu = (e1 - e0).magnitude / TileW(CSoffit), lv = (r0 - e0).magnitude / TileW(CSoffit);
        Quad(b, e0 + d, e1 + d, r1 + d, r0 + d, -faceUp, new Vector2(0, 0), new Vector2(lu, 0), new Vector2(lu, lv), new Vector2(0, lv), CellUv(CSoffit), SoffitC, SoffitC, SoffitC, SoffitC);
        Quad(b, e0 + d, e1 + d, e1, e0, new Vector3(faceUp.x, 0f, faceUp.z), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), CellUv(CTrim), GutterC, GutterC, GutterC, GutterC);
    }
    // gabled roof over the footprint's rectangle: ridge along the long axis A, gable walls at the ends
    static void Gabled(MB b, Vector3 c, Vector3 A, Vector3 Bv, float hl, float hs, float eave, float top, float ov, Color roofC, int roofCell, Color wall, int gableCell, float gmin, bool soffit)
    {
        float rh = top - eave, drop = ov * rh / Mathf.Max(hs, 0.1f), L = hl + ov, S = hs + ov, slope = Mathf.Sqrt(S * S + (rh + drop) * (rh + drop));
        Vector3 up = Vector3.up, ye = up * (eave - drop), yt = up * top;
        var tc = CellUv(roofCell); float tw = 1f / TileW(roofCell);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            Vector3 e0 = c - A * L + Bv * (S * sd) + ye, e1 = c + A * L + Bv * (S * sd) + ye, r1 = c + A * L + yt, r0 = c - A * L + yt;
            Quad(b, e0, e1, r1, r0, Bv * sd + up, new Vector2(0, 0), new Vector2(2 * L * tw, 0), new Vector2(2 * L * tw, slope * tw), new Vector2(0, slope * tw), tc, roofC, roofC, roofC, roofC);
            if (soffit && ov > 0f) SoffitQuad(b, e0, e1, r1, r0, Bv * sd + up);
        }
        // gable triangles in the end walls: plain plaster (or brick) in the building's colour
        var prev = curTint; curTint = Tint(wall);
        float gw = 1f / TileW(gableCell), gh = 1f / TileH(gableCell);
        for (int sd = -1; sd <= 1; sd += 2)
        {
            Vector3 g0 = c + A * (hl * sd) - Bv * hs + up * eave, g1 = c + A * (hl * sd) + Bv * hs + up * eave, ap = c + A * (hl * sd) + yt;
            Tri(b, g0, g1, ap, A * sd, new Vector2(0, (eave - gmin) * gh), new Vector2(2f * hs * gw, (eave - gmin) * gh), new Vector2(hs * gw, (top - gmin) * gh), CellUv(gableCell), Grey1);
        }
        curTint = prev;
    }
    // hipped roof (ridge = long half-size minus short half-size); a pyramid when the ridge is that short. hlPyr: the
    // real long half-size for a pyramidal roof on a long rectangle (called with hl = hs, so the ridge is a point)
    static void Hipped(MB b, Vector3 c, Vector3 A, Vector3 Bv, float hl, float hs, float eave, float top, float ov, Color roofC, int roofCell, bool soffit, float hlPyr = -1f)
    {
        float baseL = hlPyr > 0 ? hlPyr : hl;
        float rh = top - eave, drop = ov * rh / Mathf.Max(hs, 0.1f), L = baseL + ov, S = hs + ov, rl = Mathf.Max(0f, hl - hs);
        Vector3 up = Vector3.up, ye = up * (eave - drop), yt = up * top;
        Vector3 e00 = c - A * L - Bv * S + ye, e10 = c + A * L - Bv * S + ye, e11 = c + A * L + Bv * S + ye, e01 = c - A * L + Bv * S + ye;
        Vector3 r0 = c - A * rl + yt, r1 = c + A * rl + yt;
        var tc = CellUv(roofCell); float tw = 1f / TileW(roofCell);
        float sl = Mathf.Sqrt(S * S + (rh + drop) * (rh + drop)) * tw, el = Mathf.Sqrt((L - rl) * (L - rl) + (rh + drop) * (rh + drop)) * tw;
        Quad(b, e00, e10, r1, r0, -Bv + up, new Vector2(0, 0), new Vector2(2 * L * tw, 0), new Vector2((L + rl) * tw, sl), new Vector2((L - rl) * tw, sl), tc, roofC, roofC, roofC, roofC);
        Quad(b, e11, e01, r0, r1, Bv + up, new Vector2(0, 0), new Vector2(2 * L * tw, 0), new Vector2((L + rl) * tw, sl), new Vector2((L - rl) * tw, sl), tc, roofC, roofC, roofC, roofC);
        Tri(b, e01, e00, r0, -A + up, new Vector2(0, 0), new Vector2(2 * S * tw, 0), new Vector2(S * tw, el), tc, roofC);
        Tri(b, e10, e11, r1, A + up, new Vector2(0, 0), new Vector2(2 * S * tw, 0), new Vector2(S * tw, el), tc, roofC);
        if (soffit && ov > 0f)
        {
            SoffitQuad(b, e00, e10, r1, r0, -Bv + up); SoffitQuad(b, e11, e01, r0, r1, Bv + up);
            // hip ends: the underside as a triangle, the gutter as a quad
            var d = Vector3.down * RoofThick; float ts = 1f / TileW(CSoffit);
            Tri(b, e01 + d, e00 + d, r0 + d, A - up, new Vector2(0, 0), new Vector2(2 * S * ts, 0), new Vector2(S * ts, el / tw * ts), CellUv(CSoffit), SoffitC);
            Tri(b, e10 + d, e11 + d, r1 + d, -A - up, new Vector2(0, 0), new Vector2(2 * S * ts, 0), new Vector2(S * ts, el / tw * ts), CellUv(CSoffit), SoffitC);
        }
    }
    // a low dome over the ellipse inside the rectangle (smooth: shared vertices)
    static void Dome(MB b, Vector3 c, Vector3 A, Vector3 Bv, float ra, float rb, float eave, float rh, Color col)
    {
        const int Seg = 12, Rings = 4;
        int start = b.v.Count; var cu = CellUv(CMetal);
        for (int r = 0; r <= Rings; r++)
        {
            float th = r * Mathf.PI * 0.5f / Rings, k = Mathf.Cos(th), y = eave + rh * Mathf.Sin(th);
            for (int s = 0; s <= Seg; s++)
            {
                float a = s * Mathf.PI * 2f / Seg;
                b.v.Add(c + A * (Mathf.Cos(a) * ra * k) + Bv * (Mathf.Sin(a) * rb * k) + Vector3.up * y);
                b.uv.Add(new Vector2(s * 0.5f, r * 0.5f)); b.uv2.Add(cu); b.col.Add(col); b.t4.Add(curTint);
            }
        }
        // (A, Bv) is a right-handed pair seen from above, so the ring runs counter-clockwise: wind for Unity
        for (int r = 0; r < Rings; r++)
            for (int s = 0; s < Seg; s++)
            {
                int k0 = start + r * (Seg + 1) + s, k1 = k0 + 1, k2 = k0 + Seg + 1, k3 = k2 + 1;
                b.tri.Add(k0); b.tri.Add(k2); b.tri.Add(k1); b.tri.Add(k1); b.tri.Add(k2); b.tri.Add(k3);
            }
    }
}
