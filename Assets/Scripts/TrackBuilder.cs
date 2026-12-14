using System.Collections.Generic;
using UnityEngine;

namespace F1ManagerPrototype
{
    public class TrackData
    {
        public List<Vector3> Centerline;
        public float[] Cumulative;
        public float Length;
        public Vector3[] BroadcastSpots;

        public void Sample(float distance, out Vector3 pos, out Vector3 tangent)
        {
            float d = Mathf.Repeat(distance, Length);
            int i = 0;
            while (i < Cumulative.Length - 1 && Cumulative[i + 1] < d) i++;
            int next = (i + 1) % Centerline.Count;
            float segLen = Mathf.Max(0.001f, Cumulative[i + 1] - Cumulative[i]);
            float t = (d - Cumulative[i]) / segLen;
            pos = Vector3.Lerp(Centerline[i], Centerline[next], t);
            tangent = (Centerline[next] - Centerline[i]).normalized;
        }

        public float CurvatureAhead(float distance)
        {
            Vector3 p1, t1, p2, t2;
            Sample(distance, out p1, out t1);
            Sample(distance + 45f, out p2, out t2);
            return Vector3.Angle(t1, t2) / 55f;
        }

        public void Bounds(out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 p in Centerline)
            {
                min.x = Mathf.Min(min.x, p.x);
                min.y = Mathf.Min(min.y, p.z);
                max.x = Mathf.Max(max.x, p.x);
                max.y = Mathf.Max(max.y, p.z);
            }
        }
    }

    /// <summary>
    /// Procedural Suzuka-inspired circuit at golden hour: main straight,
    /// Turn 1, esses, grandstands, pit building, catch fencing, ad
    /// boards, trees and a Ferris wheel. Built-in render pipeline,
    /// WebGL/iPhone budget: shared materials/textures and merged
    /// batches for every repeated prop (boards, fence posts, tyres,
    /// cones, trees), so the whole circuit is a few hundred draw
    /// calls instead of a few thousand.
    ///
    /// Anti-clipping design (the old build flickered and folded):
    ///  - Ground layers never overlap in plan view. Grass, runoff,
    ///    asphalt and kerbs butt against each other as one continuous
    ///    cross-section profile, so there is no coplanar pair left to
    ///    z-fight at grazing angles (camera near 0.1 / far 1200 makes
    ///    1-2 cm separations flicker beyond ~50 m). Where surfaces do
    ///    stack (paint, aprons, gravel) the step is 5-18 cm.
    ///  - Edge lines and the rubbered racing line are baked into the
    ///    asphalt texture instead of overlay ribbons.
    ///  - Ribbon vertices use the averaged (miter) tangent and the
    ///    inner offset is clamped by the local corner radius, so a
    ///    ribbon can never fold over itself on the inside of a bend.
    ///  - The final corner is a real arc (min radius ~19 m everywhere,
    ///    was ~6 m, narrower than the asphalt half-width, which is
    ///    what folded the old track surface over itself there).
    ///  - Fence and ad boards follow the curve in short segments
    ///    (11-13 m) instead of long chords that cut across corners
    ///    onto the asphalt, and every prop sits in a clear radial
    ///    band: kerb 8.2 / boards 10.6 / armco 11.7 / distance
    ///    boards 12.3 / tyre walls 12.3-13.7 / fence 14.6 / marshal
    ///    posts 17.2 / billboards 18.5 / trees 24+.
    /// Note: the built-in Standard shader exposes no polygon-offset
    /// material property, so offsets are done geometrically (above)
    /// rather than with a render-state hack.
    /// </summary>
    public static class TrackBuilder
    {
        // Layer heights. Asphalt stays at y=0 so car tyres (root at
        // y=0.02, contact patch at ~0.01) sit exactly on it.
        private const float GrassY = -0.18f;
        private const float RunoffInnerY = -0.05f;
        private const float RunoffOuterY = -0.11f;
        private const float AsphaltY = 0f;
        private const float KerbTopY = 0.07f;
        private const float PaintTopY = 0.06f;

        public static TrackData Build(Transform parent)
        {
            batches.Clear();
            batchNames.Clear();
            batchShadows.Clear();
            obstaclePos.Clear();
            obstacleRadius.Clear();

            List<Vector3> centerline = BuildCenterline();
            TrackData data = new TrackData { Centerline = centerline };
            data.Cumulative = new float[centerline.Count + 1];
            float total = 0f;
            for (int i = 0; i < centerline.Count; i++)
            {
                data.Cumulative[i] = total;
                total += Vector3.Distance(centerline[i],
                    centerline[(i + 1) % centerline.Count]);
            }
            data.Cumulative[centerline.Count] = total;
            data.Length = total;

            BuildGround(parent);
            BuildTrackSurface(parent, centerline);
            BuildApronsAndGravel(parent, data);
            BuildStartStraightFurniture(parent, data);
            BuildScenery(parent, data);
            BuildAdBoardLining(parent, data);
            BuildCatchFencing(parent, data);
            BuildFerrisWheel(parent);
            FlushBatches(parent);

            data.BroadcastSpots = new[]
            {
                new Vector3(40f, 7f, -34f),
                new Vector3(228f, 8f, 62f),
                new Vector3(120f, 9f, 182f),
                new Vector3(-72f, 8f, 92f),
                new Vector3(-52f, 6.5f, -30f),
                new Vector3(185f, 7f, -24f)
            };
            return data;
        }

        private static List<Vector3> BuildCenterline()
        {
            // Suzuka-inspired control loop (not survey geometry). The
            // last four points form a proper final-corner arc onto the
            // straight; the old (-58,34) -> (-70,0) -> (10,0) spline
            // pinched to a ~6 m radius cusp that folded the ribbon.
            Vector2[] control =
            {
                new Vector2(-42f, 0f), new Vector2(10f, 0f),
                new Vector2(95f, 2f), new Vector2(165f, 14f),
                new Vector2(215f, 48f), new Vector2(232f, 98f),
                new Vector2(205f, 142f), new Vector2(158f, 158f),
                new Vector2(112f, 142f), new Vector2(72f, 162f),
                new Vector2(24f, 152f), new Vector2(-24f, 122f),
                new Vector2(-52f, 78f), new Vector2(-64f, 52f),
                new Vector2(-70f, 28f), new Vector2(-62f, 8f)
            };

            List<Vector3> points = new List<Vector3>();
            const int samplesPerSegment = 18;
            for (int i = 0; i < control.Length; i++)
            {
                Vector2 p0 = control[(i - 1 + control.Length) % control.Length];
                Vector2 p1 = control[i];
                Vector2 p2 = control[(i + 1) % control.Length];
                Vector2 p3 = control[(i + 2) % control.Length];
                for (int s = 0; s < samplesPerSegment; s++)
                {
                    float t = s / (float)samplesPerSegment;
                    Vector2 p = CatmullRom(p0, p1, p2, p3, t);
                    points.Add(new Vector3(p.x, 0f, p.y));
                }
            }
            return points;
        }

        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // ---- Track surface: one butt-jointed cross-section ----

        private static void BuildTrackSurface(Transform parent,
            List<Vector3> centerline)
        {
            // Runoff aprons (outside the kerbs only, sloping down to a
            // skirt that meets the grass). u=0 is the inner edge.
            RibbonProfile(parent, centerline, "Runoff L",
                new[] { -13.8f, -13.55f, -8.25f },
                new[] { GrassY, RunoffOuterY, RunoffInnerY },
                new[] { 1f, 0.96f, 0f },
                MaterialWithTexture(RunoffTexture(), 1.3f, 2.4f, 0.18f));
            RibbonProfile(parent, centerline, "Runoff R",
                new[] { 8.25f, 13.55f, 13.8f },
                new[] { RunoffInnerY, RunoffOuterY, GrassY },
                new[] { 0f, 0.96f, 1f },
                MaterialWithTexture(RunoffTexture(), 1.3f, 2.4f, 0.18f));
            // Asphalt with a small edge chamfer down to the kerb base.
            // Edge lines + racing line are in the texture (u edges /
            // centre), so nothing is layered on top of it.
            RibbonProfile(parent, centerline, "Asphalt",
                new[] { -7.05f, -7f, 7f, 7.05f },
                new[] { -0.05f, AsphaltY, AsphaltY, -0.05f },
                new[] { 0.045f, 0f, 1f, 0.955f },
                MaterialWithTexture(AsphaltTexture(), 1f, 1f, 0.62f));
            // Raised, chamfered kerbs butting against the asphalt.
            RibbonProfile(parent, centerline, "Kerb L",
                new[] { -8.2f, -8.12f, -7.12f, -7.02f },
                new[] { -0.06f, 0.055f, KerbTopY, 0f },
                new[] { 1f, 0.92f, 0.08f, 0f },
                MaterialWithTexture(KerbTexture(), 1f, 6f, 0.4f));
            RibbonProfile(parent, centerline, "Kerb R",
                new[] { 7.02f, 7.12f, 8.12f, 8.2f },
                new[] { 0f, KerbTopY, 0.055f, -0.06f },
                new[] { 0f, 0.08f, 0.92f, 1f },
                MaterialWithTexture(KerbTexture(), 1f, 6f, 0.4f));
        }

        // Full-loop ribbon with a cross-section profile. Vertices are
        // shared between segments (no overlaps, no gaps) and placed
        // with the averaged tangent; the inner offset is clamped to
        // the local corner radius so the inside edge cannot fold.
        private static void RibbonProfile(Transform parent,
            List<Vector3> centerline, string name, float[] offsets,
            float[] heights, float[] us, Material material)
        {
            int n = centerline.Count;
            int m = offsets.Length;
            Vector3[] verts = new Vector3[n * m];
            Vector2[] uvs = new Vector2[n * m];
            int[] tris = new int[n * (m - 1) * 6];
            float distance = 0f;

            for (int i = 0; i < n; i++)
            {
                Vector3 p = centerline[i];
                Vector3 prev = centerline[(i - 1 + n) % n];
                Vector3 next = centerline[(i + 1) % n];
                Vector3 tangent = (next - prev).normalized;
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);

                // Local corner radius from the heading change.
                Vector3 tIn = (p - prev).normalized;
                Vector3 tOut = (next - p).normalized;
                float angle = Vector3.Angle(tIn, tOut) * Mathf.Deg2Rad;
                float segLen = (Vector3.Distance(prev, p) +
                                Vector3.Distance(p, next)) * 0.5f;
                float radius = angle > 0.0001f ? segLen / angle : 10000f;
                // Inner side sign: cross.y > 0 means the turn centre
                // is on the +side of the centerline.
                float innerSign = Vector3.Cross(tIn, tOut).y >= 0f ? 1f : -1f;
                float maxInner = Mathf.Max(2.8f, radius - 1.2f);

                for (int j = 0; j < m; j++)
                {
                    float off = offsets[j];
                    if (off * innerSign > 0f)
                        off = innerSign * Mathf.Min(Mathf.Abs(off), maxInner);
                    verts[i * m + j] = p + side * off +
                                       Vector3.up * heights[j];
                    uvs[i * m + j] = new Vector2(us[j], distance * 0.08f);
                }
                distance += Vector3.Distance(p, next);

                int ni = (i + 1) % n;
                for (int j = 0; j < m - 1; j++)
                {
                    int a = i * m + j;
                    int b = i * m + j + 1;
                    int c = ni * m + j;
                    int d = ni * m + j + 1;
                    int o = (i * (m - 1) + j) * 6;
                    tris[o] = a; tris[o + 1] = c; tris[o + 2] = b;
                    tris[o + 3] = b; tris[o + 4] = c; tris[o + 5] = d;
                }
            }
            AddMeshObject(parent, name, verts, uvs, tris, material, false);
        }

        // Ribbon over a distance range of the lap (pit apron, gravel
        // traps, painted lines). Ends ramp down to the grass/apron so
        // there is no open cross-section or floating edge.
        private static void RibbonRange(Transform parent, TrackData data,
            string name, float startDist, float endDist, float[] offsets,
            float[] heights, float[] us, Material material, float endY)
        {
            float length = endDist - startDist;
            int steps = Mathf.Max(2, Mathf.CeilToInt(length / 5.5f));
            int m = offsets.Length;
            Vector3[] verts = new Vector3[(steps + 1) * m];
            Vector2[] uvs = new Vector2[(steps + 1) * m];
            int[] tris = new int[steps * (m - 1) * 6];

            for (int i = 0; i <= steps; i++)
            {
                float d = startDist + length * i / steps;
                Vector3 pos, tangent;
                data.Sample(d, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                bool end = i == 0 || i == steps;
                for (int j = 0; j < m; j++)
                {
                    float h = end ? endY : heights[j];
                    verts[i * m + j] = pos + side * offsets[j] +
                                       Vector3.up * h;
                    uvs[i * m + j] = new Vector2(us[j],
                        (d - startDist) * 0.08f);
                }
                if (i == steps) break;
                for (int j = 0; j < m - 1; j++)
                {
                    int a = i * m + j;
                    int b = i * m + j + 1;
                    int c = (i + 1) * m + j;
                    int dd = (i + 1) * m + j + 1;
                    int o = (i * (m - 1) + j) * 6;
                    tris[o] = a; tris[o + 1] = c; tris[o + 2] = b;
                    tris[o + 3] = b; tris[o + 4] = c; tris[o + 5] = dd;
                }
            }
            AddMeshObject(parent, name, verts, uvs, tris, material, false);
        }

        private static void AddMeshObject(Transform parent, string name,
            Vector3[] verts, Vector2[] uvs, int[] tris, Material material,
            bool castShadow)
        {
            Mesh mesh = new Mesh { name = name };
            if (verts.Length > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadow
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static void BuildGround(Transform parent)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Grass";
            ground.transform.SetParent(parent, false);
            ground.transform.position = new Vector3(80f, GrassY, 75f);
            ground.transform.localScale = new Vector3(90f, 1f, 70f);
            // 20 m texture tiles both ways (plane is 900 x 700 m), so
            // the mowing stripes in the texture read at ~5 m.
            ground.GetComponent<MeshRenderer>().sharedMaterial =
                MaterialWithTexture(GrassTexture(), 45f, 35f, 0.06f);
            ground.GetComponent<MeshRenderer>().shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            Object.Destroy(ground.GetComponent<Collider>());
        }

        // Pit-lane apron (north side of the straight, following the
        // curve so its east end never crosses the kerb) and gravel
        // traps outside the fast corners. Both sit 9-20 cm above the
        // grass and clear of the runoff profile.
        private static void BuildApronsAndGravel(Transform parent,
            TrackData data)
        {
            Material apronMat = MaterialWithTexture(AsphaltTexture(),
                1f, 1f, 0.35f, new Color(1.55f, 1.55f, 1.5f));
            // North is the negative-offset side on the straight.
            RibbonRange(parent, data, "Pit Apron", -32f, 128f,
                new[] { -22.7f, -22.5f, -9.9f, -9.7f },
                new[] { GrassY, 0.02f, 0.02f, -0.10f },
                new[] { 1f, 0.98f, 0.04f, 0f }, apronMat, GrassY);
            // Painted pit-lane edge line on the apron.
            RibbonRange(parent, data, "Pit Edge Line", -28f, 124f,
                new[] { -10.35f, -10.0f },
                new[] { 0.045f, 0.045f },
                new[] { 0f, 1f }, Flat(Color.white), 0.02f);

            Material gravelMat = MaterialWithTexture(GravelTexture(),
                2f, 2.4f, 0.05f);
            float[] gOff = { 13.6f, 13.85f, 19.8f, 20.05f };
            float[] gH = { -0.12f, -0.08f, -0.08f, GrassY };
            float[] gU = { 0f, 0.04f, 0.96f, 1f };
            // Outside Turn 1 and the final corner (positive side).
            RibbonRange(parent, data, "Gravel Turn 1", 212f, 332f,
                gOff, gH, gU, gravelMat, GrassY);
            RibbonRange(parent, data, "Gravel Final", 688f, 766f,
                gOff, gH, gU, gravelMat, GrassY);
            // Esses: gravel both sides, narrower.
            float[] eOff = { 13.6f, 13.85f, 18.3f, 18.55f };
            RibbonRange(parent, data, "Gravel Esses R", 358f, 545f,
                eOff, gH, gU, gravelMat, GrassY);
            float[] eOffL = { -18.55f, -18.3f, -13.85f, -13.6f };
            float[] eUL = { 1f, 0.96f, 0.04f, 0f };
            RibbonRange(parent, data, "Gravel Esses L", 358f, 545f,
                eOffL, gH, eUL, gravelMat, GrassY);
        }

        // ---- Start straight, pits, grandstands, furniture ----

        private static void BuildStartStraightFurniture(Transform parent,
            TrackData data)
        {
            // Main grandstand opposite the pits (south side, front
            // facing +Z toward the track), a second stand continuing
            // toward Turn 1, the Turn 1 stand facing back at the
            // corner (it used to sit on the runoff facing away), and
            // an esses stand. All fronts clear the fence line (14.6)
            // by 6 m or more.
            Grandstand(parent, new Vector3(22f, 0f, -32f), 0f, 168f, 1.38f);
            Grandstand(parent, new Vector3(164f, 0f, -37f), -10f, 96f, 1.25f);
            Grandstand(parent, new Vector3(264f, 0f, 102f), -82f, 84f, 1.2f);
            Grandstand(parent, new Vector3(96f, 0f, 198f), 168f, 104f, 1.22f);

            BuildPitBuilding(parent);

            // Armco (south) and red/white barrier blocks (north)
            // follow the curve at fixed offsets; the old straight rows
            // crossed the fence line and the track itself at the east
            // end where the circuit bends away.
            MeshBatch armco = GetBatch(
                FlatGloss(new Color(0.78f, 0.80f, 0.84f), 0.55f, 0.35f),
                "Armco", false);
            MeshBatch armcoPosts = GetBatch(
                Flat(new Color(0.32f, 0.34f, 0.38f)), "Armco Posts", false);
            for (float d = -24f; d < 196f; d += 14f)
            {
                Vector3 pos, tangent;
                data.Sample(d + 7f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Vector3 c = pos + side * 11.7f;
                armco.AddBox(c + Vector3.up * 0.72f,
                    new Vector3(0.14f, 0.34f, 13.6f), yaw);
                armco.AddBox(c + Vector3.up * 0.34f,
                    new Vector3(0.14f, 0.30f, 13.6f), yaw);
                data.Sample(d, out pos, out tangent);
                side = new Vector3(tangent.z, 0f, -tangent.x);
                armcoPosts.AddBox(pos + side * 11.85f + Vector3.up * 0.3f,
                    new Vector3(0.18f, 1.0f, 0.18f), yaw);
            }
            MeshBatch blockRed = GetBatch(
                Flat(new Color(0.82f, 0.08f, 0.09f)), "Barrier Blocks", false);
            MeshBatch blockWhite = GetBatch(
                Flat(Color.white), "Barrier Blocks W", false);
            int blockIndex = 0;
            for (float d = -18f; d < 122f; d += 7f, blockIndex++)
            {
                Vector3 pos, tangent;
                data.Sample(d + 3.5f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Vector3 c = pos - side * 12.7f;
                MeshBatch batch = blockIndex % 2 == 0 ? blockRed : blockWhite;
                batch.AddBox(c + Vector3.up * 0.4f,
                    new Vector3(0.8f, 1.0f, 6.6f), yaw);
            }

            // Pit-box markings on the apron (top at PaintTopY, clear
            // of the apron surface), cones down the pit lane and
            // timing screens behind the fence.
            MeshBatch paint = GetBatch(Flat(Color.white), "Paint", false);
            for (int i = 0; i < 11; i++)
            {
                float gx = -32f + i * 11.4f;
                paint.AddBox(new Vector3(gx, PaintTopY - 0.028f, 15.5f),
                    new Vector3(8.6f, 0.056f, 0.35f), 0f);
                paint.AddBox(new Vector3(gx, PaintTopY - 0.028f, 19.5f),
                    new Vector3(8.6f, 0.056f, 0.35f), 0f);
                paint.AddBox(new Vector3(gx - 4.3f, PaintTopY - 0.028f, 17.5f),
                    new Vector3(0.35f, 0.056f, 4.35f), 0f);
                paint.AddBox(new Vector3(gx + 4.3f, PaintTopY - 0.028f, 17.5f),
                    new Vector3(0.35f, 0.056f, 4.35f), 0f);
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 pos, tangent;
                data.Sample(8f + i * 15f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Cone(parent, pos - side * 16.9f + Vector3.up * 0.02f, 1f);
            }
            Material screenMat = EmissionMat(new Color(0.04f, 0.10f, 0.16f),
                new Color(0.10f, 0.35f, 0.55f));
            for (int i = 0; i < 4; i++)
            {
                float sx = -30f + i * 36f;
                Box(parent, "Timing Screen Post", new Vector3(sx, 2.6f, 17.6f),
                    new Vector3(0.3f, 5.6f, 0.3f), 0f, Flat(Color.gray));
                Box(parent, "Timing Screen", new Vector3(sx, 5.6f, 17.6f),
                    new Vector3(5.2f, 2.4f, 0.25f), 0f, screenMat);
                Box(parent, "Timing Screen Frame",
                    new Vector3(sx, 5.6f, 17.78f),
                    new Vector3(5.5f, 2.7f, 0.12f), 0f,
                    Flat(new Color(0.10f, 0.11f, 0.14f)));
                RegisterObstacle(new Vector3(sx, 0f, 17.6f), 8f);
            }

            // Floodlight pylons around the circuit, heads aimed at
            // the track with an emissive lamp panel on the track side.
            Material lampMat = EmissionMat(new Color(0.92f, 0.94f, 0.96f),
                new Color(0.55f, 0.58f, 0.62f));
            for (int i = 0; i < 8; i++)
            {
                Vector3 pos, tangent;
                data.Sample(i * data.Length / 8f + 60f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float sgn = i % 2 == 0 ? 1f : -1f;
                Vector3 basePos = pos + side * (24f * sgn);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Box(parent, "Floodlight Base", basePos + Vector3.up * 0.1f,
                    new Vector3(1.6f, 0.55f, 1.6f), yaw,
                    MaterialWithTexture(ConcreteTexture(), 1f, 1f, 0.1f));
                Box(parent, "Floodlight Pole", basePos + Vector3.up * 10.8f,
                    new Vector3(0.45f, 22.4f, 0.45f), 0f,
                    Flat(new Color(0.40f, 0.42f, 0.47f)));
                Box(parent, "Floodlight Head", basePos + Vector3.up * 22.4f,
                    new Vector3(0.5f, 1.7f, 4.6f), yaw,
                    Flat(new Color(0.22f, 0.24f, 0.28f)));
                Box(parent, "Floodlight Lamps",
                    basePos - side * (0.32f * sgn) + Vector3.up * 22.4f,
                    new Vector3(0.16f, 1.35f, 4.2f), yaw, lampMat);
                RegisterObstacle(basePos, 8.5f);
            }

            // Marshal posts inside the fence line with a window band
            // and light panel facing the track.
            Material panelMat = EmissionMat(new Color(0.05f, 0.05f, 0.06f),
                new Color(0.15f, 0.45f, 0.15f));
            float[] marshalDist = { 150f, 265f, 360f, 485f, 615f, 715f };
            for (int i = 0; i < marshalDist.Length; i++)
            {
                Vector3 pos, tangent;
                data.Sample(marshalDist[i], out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Vector3 mp = pos - side * 17.2f;
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Box(parent, "Marshal Plinth", mp + Vector3.up * 0.02f,
                    new Vector3(3.4f, 0.4f, 4.2f), yaw,
                    MaterialWithTexture(ConcreteTexture(), 1f, 1f, 0.1f));
                Box(parent, "Marshal Post", mp + Vector3.up * 1.7f,
                    new Vector3(2.4f, 3.0f, 3.2f), yaw,
                    Flat(new Color(0.82f, 0.83f, 0.85f)));
                Box(parent, "Marshal Window", mp + side * 1.22f +
                    Vector3.up * 2.35f, new Vector3(0.14f, 0.95f, 2.7f), yaw,
                    FlatGloss(new Color(0.16f, 0.28f, 0.42f), 0.85f, 0.1f));
                Box(parent, "Marshal Roof", mp + Vector3.up * 3.35f,
                    new Vector3(3.0f, 0.3f, 3.8f), yaw,
                    Flat(new Color(0.68f, 0.10f, 0.12f)));
                Box(parent, "Marshal Light", mp + side * 1.28f +
                    Vector3.up * 1.35f, new Vector3(0.2f, 0.9f, 1.5f), yaw,
                    panelMat);
                RegisterObstacle(mp, 9f);
            }

            // Braking distance boards before Turn 1, sample-placed in
            // the clear band between armco and fence, facing the
            // approaching cars.
            for (int i = 0; i < 3; i++)
            {
                Vector3 pos, tangent;
                data.Sample(168f + i * 27f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Vector3 bp = pos + side * 12.9f;
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Box(parent, "Distance Board Post", bp + Vector3.up * 0.9f,
                    new Vector3(0.22f, 2.6f, 0.22f), 0f, Flat(Color.gray));
                Box(parent, "Distance Board", bp + Vector3.up * 2.6f,
                    new Vector3(2.6f, 1.6f, 0.18f), yaw,
                    MaterialWithTexture(
                        BillboardTexture(new Color(0.08f, 0.08f, 0.10f)),
                        1f, 1f));
                RegisterObstacle(bp, 7f);
            }

            // Chequered start line, raised clear of the asphalt.
            Box(parent, "Start Line", new Vector3(0f, PaintTopY - 0.028f, 0f),
                new Vector3(2.2f, 0.056f, 13.6f), 0f,
                MaterialWithTexture(CheckerTexture(), 1f, 6f, 0.3f), false);

            // Painted grid slots under the actual grid positions
            // (distance -grid*11, lateral +/-2.4 in RaceManager).
            for (int grid = 0; grid < 20; grid++)
            {
                Vector3 pos, tangent;
                data.Sample(-grid * 11f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float lateral = grid % 2 == 0 ? -2.4f : 2.4f;
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Vector3 c = pos + side * lateral;
                for (int s = -1; s <= 1; s += 2)
                    paint.AddBox(c + side * (1.15f * s) +
                        Vector3.up * (PaintTopY - 0.028f),
                        new Vector3(0.18f, 0.056f, 6.2f), yaw);
                paint.AddBox(c - tangent * 3.1f +
                    Vector3.up * (PaintTopY - 0.028f),
                    new Vector3(2.48f, 0.056f, 0.18f), yaw);
            }

            // Sponsor billboards around Turn 1, the esses and the
            // back of the circuit, all facing the track and clear of
            // the fence. Registered as obstacles so no tree canopy
            // can grow through them.
            Color[] boardColors =
            {
                new Color(0.85f, 0.05f, 0.08f), new Color(0.05f, 0.25f, 0.85f),
                new Color(0.05f, 0.65f, 0.35f), new Color(0.95f, 0.75f, 0.05f),
                new Color(0.10f, 0.10f, 0.12f)
            };
            float[] boardDist = { 238f, 272f, 306f, 392f, 452f, 512f, 596f, 668f };
            float[] boardSide = { 1f, 1f, -1f, -1f, 1f, -1f, 1f, -1f };
            for (int i = 0; i < boardDist.Length; i++)
            {
                Vector3 pos, tangent;
                data.Sample(boardDist[i], out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Vector3 bp = pos + side * (18.5f * boardSide[i]);
                Vector3 toTrack = -side * boardSide[i];
                float yaw = Mathf.Atan2(toTrack.x, toTrack.z) * Mathf.Rad2Deg;
                Billboard(parent, bp, yaw,
                    boardColors[i % boardColors.Length]);
                RegisterObstacle(bp, 15f);
            }

            // Start lights gantry, legs buried through the runoff.
            Box(parent, "Gantry Left", new Vector3(0f, 3.7f, -9f),
                new Vector3(0.5f, 8.6f, 0.5f), 0f, Flat(Color.gray));
            Box(parent, "Gantry Right", new Vector3(0f, 3.7f, 9f),
                new Vector3(0.5f, 8.6f, 0.5f), 0f, Flat(Color.gray));
            Box(parent, "Gantry Beam", new Vector3(0f, 8f, 0f),
                new Vector3(0.6f, 0.8f, 19f), 0f,
                Flat(new Color(0.1f, 0.1f, 0.12f)));
            Box(parent, "Light Housing", new Vector3(-0.45f, 7.2f, 0f),
                new Vector3(0.5f, 1.1f, 8.6f), 0f,
                Flat(new Color(0.05f, 0.05f, 0.07f)));
            Box(parent, "Gantry Sign", new Vector3(0f, 9.0f, 0f),
                new Vector3(0.5f, 1.5f, 15f), 0f,
                MaterialWithTexture(
                    BillboardTexture(new Color(0.06f, 0.06f, 0.10f)), 2f, 1f));
            Material startLamp = EmissionMat(new Color(0.9f, 0.05f, 0.05f),
                new Color(0.8f, 0.02f, 0.02f));
            for (int i = 0; i < 5; i++)
            {
                GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.name = "Start Light";
                lamp.transform.SetParent(parent, false);
                lamp.transform.position =
                    new Vector3(-0.5f, 7.2f, -3.2f + i * 1.6f);
                lamp.transform.localScale = Vector3.one * 0.55f;
                lamp.GetComponent<MeshRenderer>().sharedMaterial = startLamp;
                Object.Destroy(lamp.GetComponent<Collider>());
            }

            // Trees: tall backdrop row well behind the main stands
            // (canopy reach checked against the roof line) plus
            // clusters flanking both ends of the stand line, clear of
            // the stands, fence and billboards.
            for (int i = 0; i < 13; i++)
            {
                float tx = -66f + i * 21f;
                Tree(parent, new Vector3(tx, 0f, -68f - (i % 3) * 6f),
                    1.75f + (i % 4) * 0.18f);
            }
            for (int i = 0; i < 6; i++)
            {
                Tree(parent, new Vector3(-84f - i * 13f, 0f,
                    -24f - (i % 2) * 8f), 1.2f + (i % 3) * 0.2f);
                Tree(parent, new Vector3(232f + i * 12f, 0f,
                    -28f - (i % 2) * 8f), 1.15f + (i % 3) * 0.2f);
            }
        }

        private static void BuildPitBuilding(Transform parent)
        {
            // Plinth so the building never floats above the grass.
            Box(parent, "Pit Plinth", new Vector3(25f, -0.09f, 31f),
                new Vector3(138f, 0.18f, 18f), 0f,
                MaterialWithTexture(ConcreteTexture(), 14f, 2f, 0.1f), false);
            Box(parent, "Pit Building", new Vector3(25f, 7f, 30f),
                new Vector3(130f, 14f, 16f), 0f,
                MaterialWithTexture(PitTexture(), 4f, 1f, 0.6f));
            // Roof slab seated on the walls (was floating 0.4 m).
            Box(parent, "Pit Roof", new Vector3(25f, 14.55f, 30f),
                new Vector3(136f, 1.1f, 20f), 0f,
                Flat(new Color(0.16f, 0.18f, 0.22f)));
            Box(parent, "Pit Wall", new Vector3(25f, 0.6f, 18f),
                new Vector3(130f, 1.2f, 0.6f), 0f, Flat(Color.white));
            Box(parent, "Pit Wall Cap", new Vector3(25f, 1.28f, 18f),
                new Vector3(130f, 0.16f, 0.8f), 0f,
                Flat(new Color(0.82f, 0.08f, 0.09f)));

            // Garage doors (slatted texture, tinted per team bay) and
            // sponsor signs, both embedded into the facade instead of
            // floating in front of it.
            Color[] bayTints =
            {
                new Color(0.55f, 0.58f, 0.64f), new Color(0.85f, 0.22f, 0.24f),
                new Color(0.30f, 0.42f, 0.72f), new Color(0.90f, 0.90f, 0.88f)
            };
            Color[] signColors =
            {
                new Color(0.82f, 0.06f, 0.09f), new Color(0.96f, 0.96f, 0.94f),
                new Color(0.07f, 0.12f, 0.34f), new Color(0.05f, 0.55f, 0.38f)
            };
            for (int i = 0; i < 11; i++)
            {
                float gx = -32f + i * 11.4f;
                Box(parent, "Garage Door", new Vector3(gx, 2.4f, 21.85f),
                    new Vector3(9f, 4.8f, 0.35f), 0f,
                    MaterialWithTexture(GarageTexture(), 1f, 1f, 0.45f,
                        bayTints[i % bayTints.Length]));
                Box(parent, "Garage Sign", new Vector3(gx, 5.6f, 21.85f),
                    new Vector3(9f, 1.1f, 0.35f), 0f,
                    MaterialWithTexture(
                        BillboardTexture(signColors[i % signColors.Length]),
                        1f, 1f, 0.4f));
                // Balcony support column per bay.
                Box(parent, "Balcony Column", new Vector3(gx + 5.2f, 4.6f, 19.4f),
                    new Vector3(0.32f, 9.2f, 0.32f), 0f,
                    Flat(new Color(0.35f, 0.37f, 0.42f)));
            }
            Box(parent, "Pit Balcony", new Vector3(25f, 9.2f, 20.8f),
                new Vector3(132f, 0.5f, 3.2f), 0f,
                Flat(new Color(0.20f, 0.22f, 0.27f)));
            // Glass balcony rail.
            Box(parent, "Balcony Rail", new Vector3(25f, 10.05f, 19.32f),
                new Vector3(132f, 1.2f, 0.14f), 0f,
                FlatGloss(new Color(0.45f, 0.62f, 0.78f), 0.9f, 0.1f), false);
            Box(parent, "Pit Signage", new Vector3(25f, 13.2f, 21.85f),
                new Vector3(90f, 2.2f, 0.4f), 0f,
                MaterialWithTexture(
                    BillboardTexture(new Color(0.06f, 0.06f, 0.10f)), 3f, 1f));
            // Roof plant boxes seated on the roof slab.
            for (int i = 0; i < 6; i++)
                Box(parent, "Roof Unit", new Vector3(-25f + i * 20f, 15.75f, 32f),
                    new Vector3(7f, 1.3f, 6f), 0f,
                    Flat(new Color(0.55f, 0.58f, 0.62f)));
            // Flag poles on the pit roof.
            Color[] flagColors =
            {
                new Color(0.88f, 0.10f, 0.13f), Color.white,
                new Color(0.12f, 0.24f, 0.62f)
            };
            for (int i = 0; i < 7; i++)
            {
                float fx = -28f + i * 17.5f;
                Box(parent, "Pit Flag Pole", new Vector3(fx, 17.4f, 24f),
                    new Vector3(0.1f, 4.8f, 0.1f), 0f, Flat(Color.gray));
                Box(parent, "Pit Flag", new Vector3(fx + 1.4f, 19.0f, 24f),
                    new Vector3(2.8f, 1.7f, 0.06f), 0f,
                    Flat(flagColors[i % flagColors.Length]));
            }
        }

        // ---- Scenery: tyre walls, trees, clouds, hills ----

        private static void BuildScenery(Transform parent, TrackData data)
        {
            // Double-row tyre walls outside Turn 1 / esses / final
            // corner, in the clear band inside the fence.
            TyreWallRun(data, 232f, 428f, 12.3f);
            TyreWallRun(data, 688f, 758f, 12.3f);

            // Tree line behind the fence (trunks at 24-31 m, canopy
            // reach ~7 m, so canopies clear the fence, boards and
            // billboards), skipping the furniture zones, grandstand
            // footprints and the Ferris wheel clearing. A sparser
            // scatter further out keeps 26 m clearance from every
            // part of the ribbon.
            Random.InitState(20261214);
            for (float d = 0f; d < data.Length; d += 23f)
            {
                Vector3 pos, tangent;
                data.Sample(d + Random.Range(-5f, 5f), out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    if (Random.value < 0.22f) continue;
                    Vector3 tp = pos + side * (Random.Range(24f, 31f) * sgn);
                    if (InFurnitureZone(tp)) continue;
                    if (!ClearOfCenterline(data, tp, 17f)) continue;
                    Tree(parent, tp, Random.Range(0.95f, 1.45f));
                }
            }
            int planted = 0;
            for (int attempt = 0; attempt < 300 && planted < 64; attempt++)
            {
                Vector3 pos, tangent;
                data.Sample(Random.Range(0f, data.Length), out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float offset = Random.Range(34f, 92f) *
                    (Random.value > 0.5f ? 1f : -1f);
                Vector3 tp = pos + side * offset;
                if (InFurnitureZone(tp)) continue;
                if (!ClearOfCenterline(data, tp, 26f)) continue;
                Tree(parent, tp, Random.Range(0.85f, 1.7f));
                planted++;
            }

            BuildClouds(parent);

            // Distant hazy hills on the horizon.
            for (int i = 0; i < 7; i++)
            {
                GameObject hill = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hill.name = "Hill";
                hill.transform.SetParent(parent, false);
                float angle = i / 7f * Mathf.PI * 2f;
                hill.transform.position = new Vector3(
                    80f + Mathf.Cos(angle) * 440f, -20f,
                    75f + Mathf.Sin(angle) * 370f);
                hill.transform.localScale = new Vector3(290f, 95f, 195f);
                hill.GetComponent<MeshRenderer>().sharedMaterial =
                    Flat(i % 2 == 0 ? new Color(0.40f, 0.46f, 0.36f)
                                    : new Color(0.47f, 0.50f, 0.39f));
                hill.GetComponent<MeshRenderer>().shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                Object.Destroy(hill.GetComponent<Collider>());
            }
        }

        // Zones where trees must not plant: pit/grandstand frontage,
        // Turn 1 stand + Ferris wheel, esses stand.
        private static bool InFurnitureZone(Vector3 tp)
        {
            if (tp.x > -92f && tp.x < 232f && tp.z > -72f && tp.z < 50f)
                return true;
            if (tp.x > 244f && tp.x < 348f && tp.z > 28f && tp.z < 158f)
                return true;
            if (tp.x > 38f && tp.x < 156f && tp.z > 176f && tp.z < 224f)
                return true;
            return false;
        }

        private static bool ClearOfCenterline(TrackData data, Vector3 tp,
            float clearance)
        {
            float clearSq = clearance * clearance;
            for (int i = 0; i < data.Centerline.Count; i += 2)
            {
                Vector3 c = data.Centerline[i];
                float dx = c.x - tp.x;
                float dz = c.z - tp.z;
                if (dx * dx + dz * dz < clearSq) return false;
            }
            return true;
        }

        // ---- Grandstand ----

        private static void Grandstand(Transform parent, Vector3 pos, float yaw,
            float width, float heightScale = 1f)
        {
            GameObject root = new GameObject("Grandstand");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            // Vertical stretch only: taller crowd banks/roof/flags
            // with the same footprint (local +Z faces the track).
            root.transform.localScale = new Vector3(1f, heightScale, 1f);
            Transform t = root.transform;

            // Concrete plinth: the stand sits on it, never floating
            // above the grass, and its front edge stays behind the
            // fence line.
            Box(t, "Stand Plinth", new Vector3(0f, -0.10f, -1f),
                new Vector3(width + 16f, 0.2f, 26f), 0f,
                MaterialWithTexture(ConcreteTexture(), width / 8f, 3f, 0.1f),
                false);
            Box(t, "Plinth Edge", new Vector3(0f, 0.06f, 11.8f),
                new Vector3(width + 16f, 0.12f, 0.5f), 0f,
                Flat(new Color(0.82f, 0.08f, 0.09f)), false);

            // Crowd material with a gentle emission lift so the banks
            // read bright from the chase camera even when the sun is
            // on the far side of the stand.
            Material crowdMat = CrowdMaterial(width);

            // Three sloped crowd tiers. Each tier gets a vertical
            // riser wall and a fascia strip seated on its front edge
            // (the old fascia boxes floated in front of / inside the
            // tiers), plus a handrail line.
            for (int tier = 0; tier < 3; tier++)
            {
                float cy = 3.2f + tier * 3.4f;
                float cz = 4.5f - tier * 4.2f;
                GameObject bank = Box(t, "Crowd Tier",
                    new Vector3(0f, cy, cz),
                    new Vector3(width, 4.6f, 7.5f), 0f, crowdMat);
                bank.transform.localRotation = Quaternion.Euler(-24f, 0f, 0f);
                float fasciaY = cy - 0.57f;
                float fasciaZ = cz - 0.13f;
                Box(t, "Tier Riser", new Vector3(0f, fasciaY - 1.55f,
                    fasciaZ - 0.25f), new Vector3(width, 3.3f, 0.4f), 0f,
                    Flat(new Color(0.55f, 0.58f, 0.64f)));
                Box(t, "Tier Fascia", new Vector3(0f, fasciaY, fasciaZ),
                    new Vector3(width, 1.0f, 0.35f), 0f,
                    Flat(tier == 1 ? new Color(0.85f, 0.07f, 0.10f)
                                   : new Color(0.16f, 0.20f, 0.34f)));
                Box(t, "Tier Rail", new Vector3(0f, fasciaY + 0.62f,
                    fasciaZ + 0.28f), new Vector3(width, 0.09f, 0.09f), 0f,
                    FlatGloss(new Color(0.75f, 0.78f, 0.82f), 0.7f, 0.4f),
                    false);
                // Rail posts down to the fascia, merged into a
                // world-space batch (stand transform applied here).
                MeshBatch railPosts = GetBatch(
                    FlatGloss(new Color(0.75f, 0.78f, 0.82f), 0.7f, 0.4f),
                    "Stand Rail Posts", false);
                float yawRad = yaw * Mathf.Deg2Rad;
                float cosY = Mathf.Cos(yawRad);
                float sinY = Mathf.Sin(yawRad);
                int railCount = Mathf.Max(2, Mathf.RoundToInt(width / 9f));
                for (int rp = 0; rp <= railCount; rp++)
                {
                    float lx = -width / 2f + rp * width / railCount;
                    float lz = fasciaZ + 0.28f;
                    Vector3 wp = new Vector3(
                        pos.x + lx * cosY + lz * sinY,
                        (fasciaY + 0.28f) * heightScale,
                        pos.z - lx * sinY + lz * cosY);
                    railPosts.AddBox(wp,
                        new Vector3(0.07f, 0.62f * heightScale, 0.07f), yaw);
                }
            }
            Box(t, "Grandstand Base", new Vector3(0f, 1.4f, 5f),
                new Vector3(width, 2.8f, 12f), 0f,
                Flat(new Color(0.78f, 0.80f, 0.84f)));
            // Entrance portals along the base front.
            int portals = Mathf.Max(3, Mathf.RoundToInt(width / 24f));
            for (int i = 0; i < portals; i++)
            {
                float x = -width / 2f + (i + 0.5f) * width / portals;
                Box(t, "Stand Entrance", new Vector3(x, 1.25f, 11.02f),
                    new Vector3(5.5f, 2.5f, 0.25f), 0f,
                    Flat(new Color(0.12f, 0.14f, 0.20f)), false);
            }
            // Side walls with a sloped top following the roof, and a
            // back wall closing the stand (no see-through gaps).
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject wall = Box(t, "Stand Side",
                    new Vector3(side * width / 2f, 7.1f, 0f),
                    new Vector3(0.8f, 15.2f, 16f), 0f,
                    Flat(new Color(0.70f, 0.72f, 0.77f)));
                wall.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            }
            Box(t, "Stand Back", new Vector3(0f, 7.6f, -8.2f),
                new Vector3(width + 1.6f, 15.8f, 0.8f), 0f,
                Flat(new Color(0.66f, 0.68f, 0.73f)));

            // Sloped pale roof with panel texture, dark soffit,
            // signage fascia and columns whose tops meet the roof
            // underside exactly (front columns used to poke through).
            Material roofMat = TexturedEmissionMat(RoofTexture(),
                width / 14f, 1.6f, new Color(0.16f, 0.17f, 0.18f));
            GameObject roof = Box(t, "Grandstand Roof",
                new Vector3(0f, 15.2f, -0.5f),
                new Vector3(width + 9f, 0.6f, 22f), 0f, roofMat);
            roof.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            GameObject soffit = Box(t, "Roof Soffit",
                new Vector3(0f, 14.82f, -0.5f),
                new Vector3(width + 8f, 0.18f, 21f), 0f,
                Flat(new Color(0.30f, 0.32f, 0.37f)), false);
            soffit.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            Box(t, "Roof Fascia", new Vector3(0f, 13.9f, 9.4f),
                new Vector3(width + 9f, 2.7f, 0.5f), 0f,
                MaterialWithTexture(
                    BillboardTexture(new Color(0.84f, 0.06f, 0.09f)), 5f, 1f));
            Box(t, "Roof Truss", new Vector3(0f, 13.1f, 9.0f),
                new Vector3(width + 6f, 0.35f, 0.35f), 0f,
                Flat(new Color(0.30f, 0.32f, 0.37f)));

            // Hanging sponsor banners between the front columns,
            // seated against the column line.
            Color[] bannerColors =
            {
                new Color(0.84f, 0.06f, 0.09f), new Color(0.95f, 0.95f, 0.93f),
                new Color(0.08f, 0.14f, 0.36f)
            };
            int banners = Mathf.Max(3, Mathf.RoundToInt(width / 22f));
            for (int i = 0; i < banners; i++)
            {
                float x = -width / 2f + (i + 0.5f) * width / banners;
                Box(t, "Stand Banner", new Vector3(x, 11.1f, 8.95f),
                    new Vector3(width / banners - 2.5f, 2.1f, 0.18f), 0f,
                    MaterialWithTexture(
                        BillboardTexture(bannerColors[i % bannerColors.Length]),
                        1f, 1f, 0.4f), false);
            }
            int posts = Mathf.Max(3, Mathf.RoundToInt(width / 18f));
            for (int i = 0; i <= posts; i++)
            {
                float x = -width / 2f + i * width / posts;
                // Back posts reach the high side of the roof.
                Box(t, "Roof Post", new Vector3(x, 7.95f, -8.5f),
                    new Vector3(0.55f, 15.9f, 0.55f), 0f,
                    Flat(new Color(0.35f, 0.37f, 0.42f)));
                // Front columns stop at the low roof edge.
                Box(t, "Front Column", new Vector3(x, 6.9f, 8.8f),
                    new Vector3(0.38f, 13.8f, 0.38f), 0f,
                    Flat(new Color(0.42f, 0.44f, 0.49f)));
            }
            // Stair towers with banners seated on their front face.
            for (int side = -1; side <= 1; side += 2)
            {
                Box(t, "Stair Tower",
                    new Vector3(side * (width / 2f + 2.6f), 6.5f, 1f),
                    new Vector3(4.4f, 13f, 11f), 0f,
                    Flat(new Color(0.62f, 0.64f, 0.69f)));
                Box(t, "Tower Cap",
                    new Vector3(side * (width / 2f + 2.6f), 13.25f, 1f),
                    new Vector3(5.0f, 0.5f, 11.6f), 0f,
                    Flat(new Color(0.40f, 0.42f, 0.47f)));
                Box(t, "Tower Banner",
                    new Vector3(side * (width / 2f + 2.6f), 9.5f, 6.55f),
                    new Vector3(3.4f, 6.5f, 0.25f), 0f,
                    MaterialWithTexture(BillboardTexture(
                        side < 0 ? new Color(0.72f, 0.07f, 0.10f)
                                 : new Color(0.10f, 0.16f, 0.34f)), 1f, 1f),
                    false);
                // Stair slit windows down the tower front.
                for (int w = 0; w < 2; w++)
                    Box(t, "Tower Window",
                        new Vector3(side * (width / 2f + 2.6f),
                            2.2f + w * 2.6f, 6.56f),
                        new Vector3(1.1f, 1.5f, 0.18f), 0f,
                        FlatGloss(new Color(0.20f, 0.34f, 0.50f), 0.85f, 0.1f),
                        false);
            }
            // Flags along the roof line.
            Color[] flagColors =
            {
                new Color(0.88f, 0.10f, 0.13f), new Color(0.97f, 0.97f, 0.95f),
                new Color(0.12f, 0.24f, 0.62f), new Color(0.95f, 0.72f, 0.16f)
            };
            int flags = Mathf.RoundToInt(width / 12f);
            for (int i = 0; i < flags; i++)
            {
                float x = -width / 2f + 6f + i * 12f;
                Box(t, "Flag Pole", new Vector3(x, 17.9f, -6f),
                    new Vector3(0.10f, 5.4f, 0.10f), 0f, Flat(Color.gray));
                Box(t, "Flag", new Vector3(x + 1.6f, 19.6f, -6f),
                    new Vector3(3.2f, 1.9f, 0.06f), 0f,
                    Flat(flagColors[i % flagColors.Length]), false);
            }
        }

        private static readonly Dictionary<float, Material> CrowdMats =
            new Dictionary<float, Material>();

        private static Material CrowdMaterial(float width)
        {
            Material mat;
            if (CrowdMats.TryGetValue(width, out mat)) return mat;
            mat = NewStandardMaterial("StandardEmission");
            mat.mainTexture = CrowdTexture();
            mat.mainTextureScale = new Vector2(width / 20f, 1.15f);
            mat.SetFloat("_Glossiness", 0.05f);
            mat.SetFloat("_Metallic", 0f);
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", CrowdTexture());
            mat.SetColor("_EmissionColor", new Color(0.34f, 0.34f, 0.34f));
            CrowdMats[width] = mat;
            return mat;
        }

        // ---- Catch fencing: 8.5 m segments, follows the whole lap ----

        private static void BuildCatchFencing(Transform parent, TrackData data)
        {
            Material meshMat = FenceMaterial();
            MeshBatch posts = GetBatch(FencePostMaterial(),
                "Fence Posts", false);
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                // 8 arc chunks per side so transparent sorting stays
                // roughly correct around the lap.
                const int chunks = 8;
                for (int chunk = 0; chunk < chunks; chunk++)
                {
                    float start = data.Length * chunk / chunks;
                    float end = data.Length * (chunk + 1) / chunks;
                    int steps = Mathf.CeilToInt((end - start) / 8.5f);
                    Vector3[] verts = new Vector3[(steps + 1) * 2];
                    Vector2[] uvs = new Vector2[(steps + 1) * 2];
                    int[] tris = new int[steps * 6];
                    Vector3 prevPoint = Vector3.zero;
                    for (int i = 0; i <= steps; i++)
                    {
                        float d = start + (end - start) * i / steps;
                        Vector3 pos, tangent;
                        data.Sample(d, out pos, out tangent);
                        Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                        Vector3 p = pos + side * (14.6f * sgn);
                        verts[i * 2] = p + Vector3.up * -0.25f;
                        verts[i * 2 + 1] = p + Vector3.up * 5.25f;
                        uvs[i * 2] = new Vector2(d * 0.55f, 0f);
                        uvs[i * 2 + 1] = new Vector2(d * 0.55f, 2.3f);
                        if (i > 0)
                        {
                            int a = (i - 1) * 2;
                            int o = (i - 1) * 6;
                            tris[o] = a; tris[o + 1] = a + 2; tris[o + 2] = a + 1;
                            tris[o + 3] = a + 1; tris[o + 4] = a + 2;
                            tris[o + 5] = a + 3;
                            // Rails between stations (batched boxes
                            // meeting exactly at the posts).
                            Vector3 mid = (prevPoint + p) * 0.5f;
                            float chord = Vector3.Distance(prevPoint, p);
                            float yaw = Mathf.Atan2(p.x - prevPoint.x,
                                p.z - prevPoint.z) * Mathf.Rad2Deg;
                            posts.AddBox(mid + Vector3.up * 5.32f,
                                new Vector3(0.16f, 0.16f, chord), yaw);
                            posts.AddBox(mid + Vector3.up * 2.6f,
                                new Vector3(0.08f, 0.08f, chord), yaw);
                            posts.AddBox(mid + Vector3.up * 0.15f,
                                new Vector3(0.12f, 0.12f, chord), yaw);
                        }
                        float postYaw = Mathf.Atan2(tangent.x, tangent.z) *
                                        Mathf.Rad2Deg;
                        posts.AddBox(p + Vector3.up * 2.45f,
                            new Vector3(0.22f, 5.7f, 0.22f), postYaw);
                        prevPoint = p;
                    }
                    GameObject go = new GameObject("Catch Fence");
                    go.transform.SetParent(parent, false);
                    Mesh mesh = new Mesh { name = "Catch Fence" };
                    mesh.vertices = verts;
                    mesh.uv = uvs;
                    mesh.triangles = tris;
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = meshMat;
                    renderer.shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
        }

        private static Material fenceMaterial;

        private static Material FenceMaterial()
        {
            if (fenceMaterial != null) return fenceMaterial;
            Material mat = NewStandardMaterial("StandardTransparent");
            mat.mainTexture = FenceTexture();
            mat.color = new Color(0.42f, 0.46f, 0.52f, 0.85f);
            mat.SetFloat("_Glossiness", 0.3f);
            mat.SetFloat("_Metallic", 0.4f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_Mode", 3f);
            mat.SetInt("_SrcBlend",
                (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend",
                (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.renderQueue = 3000;
            fenceMaterial = mat;
            return mat;
        }

        private static Material fencePostMaterial;

        private static Material FencePostMaterial()
        {
            if (fencePostMaterial == null)
                fencePostMaterial = FlatGloss(new Color(0.15f, 0.16f, 0.19f),
                    0.15f, 0.3f);
            return fencePostMaterial;
        }

        // ---- Billboards, tyre walls, cones ----

        // yaw turns local +Z (the board face) toward the track.
        private static void Billboard(Transform parent, Vector3 pos, float yaw,
            Color color)
        {
            GameObject root = new GameObject("Billboard");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Transform t = root.transform;
            Box(t, "Board", new Vector3(0f, 2.4f, 0f),
                new Vector3(16f, 3.6f, 0.3f), 0f,
                MaterialWithTexture(BillboardTexture(color), 1f, 1f, 0.55f));
            Box(t, "Board Frame Top", new Vector3(0f, 4.35f, 0f),
                new Vector3(16.4f, 0.28f, 0.42f), 0f,
                Flat(new Color(0.10f, 0.11f, 0.14f)));
            Box(t, "Board Frame Bottom", new Vector3(0f, 0.45f, 0f),
                new Vector3(16.4f, 0.28f, 0.42f), 0f,
                Flat(new Color(0.10f, 0.11f, 0.14f)));
            // Support legs behind the board, buried into the grass,
            // with a cross bar.
            for (int s = -1; s <= 1; s += 2)
                Box(t, "Board Leg", new Vector3(6f * s, 1.9f, -0.55f),
                    new Vector3(0.3f, 4.6f, 0.3f), 0f, Flat(Color.gray));
            Box(t, "Board Cross Bar", new Vector3(0f, 3.6f, -0.55f),
                new Vector3(12.3f, 0.25f, 0.25f), 0f, Flat(Color.gray));
        }

        private static void TyreWallRun(TrackData data, float startDist,
            float endDist, float offset)
        {
            MeshBatch red = GetBatch(
                MaterialWithTexture(TyreTexture(), 1f, 1f, 0.35f,
                    new Color(0.78f, 0.14f, 0.15f)), "Tyre Wall R", false);
            MeshBatch white = GetBatch(
                MaterialWithTexture(TyreTexture(), 1f, 1f, 0.35f,
                    new Color(0.92f, 0.92f, 0.90f)), "Tyre Wall W", false);
            int index = 0;
            for (float d = startDist; d < endDist; d += 6.8f, index++)
            {
                Vector3 pos, tangent;
                data.Sample(d, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                for (int row = 0; row < 2; row++)
                {
                    Vector3 c = pos + side * (offset + row * 0.95f);
                    MeshBatch batch = (index + row) % 2 == 0 ? red : white;
                    for (int level = 0; level < 3; level++)
                    {
                        Vector3 p = c + Vector3.up * (0.20f + level * 0.58f);
                        batch.AddMesh(TyreMesh(), Matrix4x4.TRS(p,
                            Quaternion.Euler(0f, yaw, 0f),
                            new Vector3(0.95f, 0.58f, 0.95f)));
                    }
                }
            }
        }

        // Traffic cone: stacked frustums (orange / white / orange)
        // on a base plate, all batched.
        private static void Cone(Transform parent, Vector3 pos, float scale)
        {
            MeshBatch orange = GetBatch(
                Flat(new Color(0.85f, 0.38f, 0.10f)), "Cones", false);
            MeshBatch white = GetBatch(Flat(Color.white), "Cone Bands", false);
            MeshBatch baseBatch = GetBatch(
                Flat(new Color(0.25f, 0.16f, 0.10f)), "Cone Bases", false);
            baseBatch.AddBox(pos + Vector3.up * (0.03f * scale),
                new Vector3(0.44f, 0.06f, 0.44f) * scale, 0f);
            AddFrustum(orange, pos, scale, 0.05f, 0.33f, 0.20f, 0.145f);
            AddFrustum(white, pos, scale, 0.33f, 0.50f, 0.145f, 0.11f);
            AddFrustum(orange, pos, scale, 0.50f, 0.74f, 0.11f, 0.045f);
        }

        private static readonly Dictionary<string, Mesh> frustumMeshes =
            new Dictionary<string, Mesh>();

        private static void AddFrustum(MeshBatch batch, Vector3 pos,
            float scale, float y0, float y1, float r0, float r1)
        {
            string key = r0.ToString("0.000") + "|" + r1.ToString("0.000");
            Mesh mesh;
            if (!frustumMeshes.TryGetValue(key, out mesh))
            {
                mesh = LatheMesh(new[]
                {
                    new Vector2(0.001f, -0.5f), new Vector2(r0, -0.5f),
                    new Vector2(r1, 0.5f), new Vector2(0.001f, 0.5f)
                }, 12, "Cone Segment");
                frustumMeshes[key] = mesh;
            }
            batch.AddMesh(mesh, Matrix4x4.TRS(
                pos + Vector3.up * ((y0 + y1) * 0.5f * scale),
                Quaternion.identity,
                new Vector3(scale, (y1 - y0) * scale, scale)));
        }

        // ---- Trees (batched, dark irregular canopies) ----

        private static Material[] treeGreens;
        private static Material trunkMaterial;
        private static Mesh[] canopyMeshes;

        // Deterministic 0..1 hash so tree shapes do not depend on
        // the global Random state at build time.
        private static float Hash01(float seed)
        {
            float v = Mathf.Sin(seed * 12.9898f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        private static void EnsureTreeAssets()
        {
            if (treeGreens != null) return;
            // Dark, desaturated greens multiplied by a leaf-noise
            // texture - no bright lime/cartoon tones.
            Color[] greens =
            {
                new Color(0.20f, 0.38f, 0.21f), new Color(0.25f, 0.44f, 0.22f),
                new Color(0.30f, 0.48f, 0.26f), new Color(0.17f, 0.34f, 0.22f),
                new Color(0.33f, 0.51f, 0.29f)
            };
            treeGreens = new Material[greens.Length];
            for (int i = 0; i < greens.Length; i++)
                treeGreens[i] = MaterialWithTexture(CanopyTexture(),
                    2f, 2f, 0.04f, greens[i]);
            trunkMaterial = MaterialWithTexture(BarkTexture(),
                1f, 2f, 0.05f, new Color(0.42f, 0.33f, 0.24f));
            canopyMeshes = new[] { BlobMesh(1.7f), BlobMesh(4.3f), BlobMesh(8.9f) };
        }

        // Irregular low-poly sphere (vertex-noise displaced) so
        // canopies have a broken, leafy silhouette instead of a
        // smooth lollipop.
        private static Mesh BlobMesh(float seed)
        {
            const int lon = 10;
            const int lat = 7;
            Vector3[] verts = new Vector3[(lat + 1) * (lon + 1)];
            Vector2[] uvs = new Vector2[verts.Length];
            for (int j = 0; j <= lat; j++)
            {
                float phi = j / (float)lat * Mathf.PI;
                for (int i = 0; i <= lon; i++)
                {
                    float theta = i / (float)lon * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(
                        Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi),
                        Mathf.Sin(phi) * Mathf.Sin(theta));
                    float bump = 0.82f + Hash01(seed + j * 13.1f +
                        (i % lon) * 7.7f) * 0.38f;
                    int idx = j * (lon + 1) + i;
                    verts[idx] = dir * (0.5f * bump);
                    uvs[idx] = new Vector2(i / (float)lon, j / (float)lat);
                }
            }
            int[] tris = new int[lat * lon * 6];
            int o = 0;
            for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                int a = j * (lon + 1) + i;
                int b = a + 1;
                int c = a + lon + 1;
                int d = c + 1;
                tris[o++] = a; tris[o++] = b; tris[o++] = c;
                tris[o++] = b; tris[o++] = d; tris[o++] = c;
            }
            Mesh mesh = new Mesh { name = "Canopy Blob" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Tree(Transform parent, Vector3 pos, float scale)
        {
            // Never grow through a billboard, floodlight, marshal
            // post or timing screen.
            for (int i = 0; i < obstaclePos.Count; i++)
            {
                float dx = obstaclePos[i].x - pos.x;
                float dz = obstaclePos[i].z - pos.z;
                float r = obstacleRadius[i];
                if (dx * dx + dz * dz < r * r) return;
            }
            EnsureTreeAssets();
            MeshBatch trunks = GetBatch(trunkMaterial, "Tree Trunks", true);
            float seed = pos.x * 3.17f + pos.z * 5.71f;
            float trunkH = (3.1f + Hash01(seed + 1f) * 1.7f) * scale;
            // Trunk buried below the grass so it never floats.
            trunks.AddMesh(TrunkMesh(), Matrix4x4.TRS(
                pos + Vector3.up * ((trunkH - 0.45f) * 0.5f),
                Quaternion.Euler(0f, Hash01(seed + 3f) * 360f, 0f),
                new Vector3(0.36f * scale, trunkH + 0.45f, 0.36f * scale)));
            // Branches reaching into the crown.
            for (int b = 0; b < 3; b++)
            {
                float ba = Hash01(seed + 40f + b * 6.7f) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(ba) * 0.55f, 1f,
                    Mathf.Sin(ba) * 0.55f).normalized;
                Vector3 centre = pos + Vector3.up * (trunkH + 0.3f * scale) +
                    dir * (0.75f * scale);
                trunks.AddMesh(TrunkMesh(), Matrix4x4.TRS(centre,
                    Quaternion.FromToRotation(Vector3.up, dir),
                    new Vector3(0.15f * scale, 1.9f * scale, 0.15f * scale)));
            }

            // 3-5 offset blobs clustered around the crown (not
            // stacked in a tower), varied size/height/tone per blob,
            // merged into one batch per green tone.
            int blobs = 3 + Mathf.FloorToInt(Hash01(seed + 2f) * 3f);
            float crownY = trunkH + 1.15f * scale;
            for (int i = 0; i < blobs; i++)
            {
                float h1 = Hash01(seed + 10f + i * 3.3f);
                float h2 = Hash01(seed + 20f + i * 4.1f);
                float h3 = Hash01(seed + 30f + i * 5.3f);
                float angle = h1 * Mathf.PI * 2f;
                float spread = i == 0 ? 0f : (1.1f + h2 * 1.5f) * scale;
                Vector3 blobPos = pos + new Vector3(
                    Mathf.Cos(angle) * spread,
                    crownY + (i == 0 ? 0.55f * scale
                                     : (h3 - 0.45f) * 1.9f * scale),
                    Mathf.Sin(angle) * spread);
                float w = (i == 0 ? 4.6f : 2.7f + h2 * 1.9f) * scale;
                Material green = treeGreens[
                    Mathf.FloorToInt(h1 * treeGreens.Length) % treeGreens.Length];
                MeshBatch batch = GetBatch(green, "Tree Canopies", true);
                batch.AddMesh(
                    canopyMeshes[Mathf.FloorToInt(h3 * canopyMeshes.Length) %
                                 canopyMeshes.Length],
                    Matrix4x4.TRS(blobPos,
                        Quaternion.Euler(h2 * 40f - 20f, h1 * 360f,
                            h3 * 40f - 20f),
                        new Vector3(w, w * (0.66f + h3 * 0.22f),
                            w * (0.82f + h1 * 0.36f))));
            }
        }

        // ---- Obstacle registry (tree clearance) ----

        private static readonly List<Vector3> obstaclePos =
            new List<Vector3>();
        private static readonly List<float> obstacleRadius =
            new List<float>();

        private static void RegisterObstacle(Vector3 pos, float radius)
        {
            obstaclePos.Add(pos);
            obstacleRadius.Add(radius);
        }

        // ---- Merged mesh batches ----

        private sealed class MeshBatch
        {
            private readonly List<Vector3> verts = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> tris = new List<int>();

            // Yaw-oriented box with per-face UVs (texture reads
            // correctly on the +/-X and +/-Z faces).
            public void AddBox(Vector3 centre, Vector3 size, float yawDeg)
            {
                float yaw = yawDeg * Mathf.Deg2Rad;
                float cos = Mathf.Cos(yaw);
                float sin = Mathf.Sin(yaw);
                // Face corners as sign triples, CCW from outside,
                // with matching UVs.
                int[][] faces =
                {
                    new[] { -1,-1, 1,  1,-1, 1,  1, 1, 1, -1, 1, 1 },
                    new[] {  1,-1,-1, -1,-1,-1, -1, 1,-1,  1, 1,-1 },
                    new[] {  1,-1, 1,  1,-1,-1,  1, 1,-1,  1, 1, 1 },
                    new[] { -1,-1,-1, -1,-1, 1, -1, 1, 1, -1, 1,-1 },
                    new[] { -1, 1, 1,  1, 1, 1,  1, 1,-1, -1, 1,-1 },
                    new[] { -1,-1,-1,  1,-1,-1,  1,-1, 1, -1,-1, 1 }
                };
                Vector3[] faceNormals =
                {
                    Vector3.forward, Vector3.back, Vector3.right,
                    Vector3.left, Vector3.up, Vector3.down
                };
                for (int f = 0; f < 6; f++)
                {
                    int baseIndex = verts.Count;
                    Vector3 n = faceNormals[f];
                    Vector3 worldNormal = new Vector3(
                        n.x * cos + n.z * sin, n.y, -n.x * sin + n.z * cos);
                    for (int c = 0; c < 4; c++)
                    {
                        float sx = faces[f][c * 3];
                        float sy = faces[f][c * 3 + 1];
                        float sz = faces[f][c * 3 + 2];
                        Vector3 local = new Vector3(
                            sx * size.x * 0.5f, sy * size.y * 0.5f,
                            sz * size.z * 0.5f);
                        verts.Add(centre + new Vector3(
                            local.x * cos + local.z * sin, local.y,
                            -local.x * sin + local.z * cos));
                        normals.Add(worldNormal);
                        // u along the face's horizontal axis.
                        float u = f < 2 ? (sx + 1f) * 0.5f
                                : f < 4 ? (sz + 1f) * 0.5f
                                : (sx + 1f) * 0.5f;
                        float v = f < 4 ? (sy + 1f) * 0.5f
                                         : (sz + 1f) * 0.5f;
                        uvs.Add(new Vector2(u, v));
                    }
                    tris.Add(baseIndex); tris.Add(baseIndex + 1);
                    tris.Add(baseIndex + 2);
                    tris.Add(baseIndex); tris.Add(baseIndex + 2);
                    tris.Add(baseIndex + 3);
                }
            }

            public void AddMesh(Mesh mesh, Matrix4x4 matrix)
            {
                int baseIndex = verts.Count;
                Vector3[] mv = mesh.vertices;
                Vector3[] mn = mesh.normals;
                Vector2[] mu = mesh.uv;
                int[] mt = mesh.triangles;
                for (int i = 0; i < mv.Length; i++)
                {
                    verts.Add(matrix.MultiplyPoint3x4(mv[i]));
                    normals.Add(matrix.MultiplyVector(mn[i]).normalized);
                    uvs.Add(mu.Length > i ? mu[i] : Vector2.zero);
                }
                for (int i = 0; i < mt.Length; i++)
                    tris.Add(baseIndex + mt[i]);
            }

            public void Build(Transform parent, string name,
                Material material, bool castShadow)
            {
                if (verts.Count == 0) return;
                Mesh mesh = new Mesh { name = name };
                if (verts.Count > 65000)
                    mesh.indexFormat =
                        UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                GameObject go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = castShadow
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
        }

        private static readonly Dictionary<Material, MeshBatch> batches =
            new Dictionary<Material, MeshBatch>();
        private static readonly Dictionary<Material, string> batchNames =
            new Dictionary<Material, string>();
        private static readonly Dictionary<Material, bool> batchShadows =
            new Dictionary<Material, bool>();

        private static MeshBatch GetBatch(Material material, string name,
            bool castShadow)
        {
            MeshBatch batch;
            if (!batches.TryGetValue(material, out batch))
            {
                batch = new MeshBatch();
                batches[material] = batch;
                batchNames[material] = name;
                batchShadows[material] = castShadow;
            }
            return batch;
        }

        private static void FlushBatches(Transform parent)
        {
            foreach (KeyValuePair<Material, MeshBatch> pair in batches)
                pair.Value.Build(parent, batchNames[pair.Key], pair.Key,
                    batchShadows[pair.Key]);
            batches.Clear();
            batchNames.Clear();
            batchShadows.Clear();
        }

        // ---- Lathed prop meshes (tyre, trunk, cone) ----

        // Profile points are (radius, height), traversed
        // counter-clockwise so faces point outward.
        private static Mesh LatheMesh(Vector2[] profile, int segments,
            string name)
        {
            int m = profile.Length;
            Vector3[] verts = new Vector3[(segments + 1) * m];
            Vector2[] uvs = new Vector2[verts.Length];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float cos = Mathf.Cos(a);
                float sin = Mathf.Sin(a);
                for (int j = 0; j < m; j++)
                {
                    verts[i * m + j] = new Vector3(
                        cos * profile[j].x, profile[j].y, sin * profile[j].x);
                    uvs[i * m + j] = new Vector2(
                        i / (float)segments * 4f, j / (float)(m - 1));
                }
            }
            int[] tris = new int[segments * (m - 1) * 6];
            int o = 0;
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < m - 1; j++)
            {
                int a = i * m + j;
                int b = (i + 1) * m + j;
                int c = b + 1;
                int d = a + 1;
                tris[o++] = a; tris[o++] = c; tris[o++] = b;
                tris[o++] = a; tris[o++] = d; tris[o++] = c;
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh tyreMesh;
        private static Mesh trunkMesh;

        private static Mesh TyreMesh()
        {
            if (tyreMesh == null)
                tyreMesh = LatheMesh(new[]
                {
                    new Vector2(0.30f, -0.5f), new Vector2(0.46f, -0.5f),
                    new Vector2(0.50f, -0.30f), new Vector2(0.50f, 0.30f),
                    new Vector2(0.46f, 0.5f), new Vector2(0.30f, 0.5f),
                    new Vector2(0.30f, -0.5f)
                }, 14, "Tyre");
            return tyreMesh;
        }

        private static Mesh TrunkMesh()
        {
            if (trunkMesh == null)
                trunkMesh = LatheMesh(new[]
                {
                    new Vector2(0.001f, -0.5f), new Vector2(0.5f, -0.5f),
                    new Vector2(0.40f, 0.5f), new Vector2(0.001f, 0.5f)
                }, 8, "Trunk");
            return trunkMesh;
        }


        // ---- Shared primitives and materials ----

        public static GameObject Box(Transform parent, string name, Vector3 pos,
            Vector3 size, float yaw, Material material)
        {
            return Box(parent, name, pos, size, yaw, material, true);
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos,
            Vector3 size, float yaw, Material material, bool castShadow)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            if (material != null)
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.GetComponent<MeshRenderer>().shadowCastingMode = castShadow
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        // Clone a Resources template material so the Standard shader
        // (and its transparent/emission variants) is referenced by an
        // asset and is not stripped from player builds. Shader.Find
        // alone renders magenta.
        public static Material NewStandardMaterial(string template = "StandardOpaque")
        {
            Material source = Resources.Load<Material>(template);
            if (source != null) return new Material(source);
            Shader shader = Shader.Find("Standard");
            return shader != null ? new Material(shader) : null;
        }

        // Flat colours are cached and shared circuit-wide (and by
        // the cars). Callers must not mutate the returned material;
        // use EmissionMat / FlatGloss for variants.
        private static readonly Dictionary<string, Material> flatCache =
            new Dictionary<string, Material>();

        public static Material Flat(Color color, string template = "StandardOpaque")
        {
            return FlatGloss(color, 0.35f, 0.05f, template);
        }

        public static Material FlatGloss(Color color, float glossiness,
            float metallic, string template = "StandardOpaque")
        {
            string key = template + "|" + ColorKey(color) + "|" +
                         glossiness.ToString("0.00") + "|" +
                         metallic.ToString("0.00");
            Material mat;
            if (flatCache.TryGetValue(key, out mat)) return mat;
            mat = NewStandardMaterial(template);
            mat.color = color;
            mat.SetFloat("_Glossiness", glossiness);
            mat.SetFloat("_Metallic", metallic);
            flatCache[key] = mat;
            return mat;
        }

        private static readonly Dictionary<string, Material> emissionCache =
            new Dictionary<string, Material>();

        public static Material EmissionMat(Color color, Color emission)
        {
            string key = ColorKey(color) + "|" + ColorKey(emission);
            Material mat;
            if (emissionCache.TryGetValue(key, out mat)) return mat;
            mat = NewStandardMaterial("StandardEmission");
            mat.color = color;
            mat.SetFloat("_Glossiness", 0.35f);
            mat.SetFloat("_Metallic", 0.05f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            emissionCache[key] = mat;
            return mat;
        }

        private static string ColorKey(Color c)
        {
            return Mathf.RoundToInt(c.r * 255f) + "," +
                   Mathf.RoundToInt(c.g * 255f) + "," +
                   Mathf.RoundToInt(c.b * 255f) + "," +
                   Mathf.RoundToInt(c.a * 255f);
        }

        private static readonly Dictionary<string, Material> textureMatCache =
            new Dictionary<string, Material>();

        private static Material MaterialWithTexture(Texture2D texture,
            float scaleX, float scaleY, float glossiness = 0.25f)
        {
            return MaterialWithTexture(texture, scaleX, scaleY, glossiness,
                Color.white);
        }

        private static Material MaterialWithTexture(Texture2D texture,
            float scaleX, float scaleY, float glossiness, Color tint)
        {
            string key = texture.GetInstanceID() + "|" +
                         scaleX.ToString("0.00") + "|" +
                         scaleY.ToString("0.00") + "|" +
                         glossiness.ToString("0.00") + "|" + ColorKey(tint);
            Material mat;
            if (textureMatCache.TryGetValue(key, out mat)) return mat;
            mat = NewStandardMaterial();
            mat.mainTexture = texture;
            mat.mainTextureScale = new Vector2(scaleX, scaleY);
            mat.color = tint;
            mat.SetFloat("_Glossiness", glossiness);
            mat.SetFloat("_Metallic", 0.02f);
            textureMatCache[key] = mat;
            return mat;
        }

        private static Material TexturedEmissionMat(Texture2D texture,
            float scaleX, float scaleY, Color emission)
        {
            string key = "E|" + texture.GetInstanceID() + "|" +
                         scaleX.ToString("0.00") + "|" +
                         scaleY.ToString("0.00") + "|" + ColorKey(emission);
            Material mat;
            if (textureMatCache.TryGetValue(key, out mat)) return mat;
            mat = NewStandardMaterial("StandardEmission");
            mat.mainTexture = texture;
            mat.mainTextureScale = new Vector2(scaleX, scaleY);
            mat.SetFloat("_Glossiness", 0.3f);
            mat.SetFloat("_Metallic", 0.05f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            textureMatCache[key] = mat;
            return mat;
        }

        // ---- Continuous ad boards lining the circuit ----

        // Short (11 m) segments following the curve, merged into one
        // batch per sponsor colour. The old 22 m straight chords cut
        // across corners and their ends landed on the asphalt
        // (5.6 m from the centerline on the tightest bend); at 11 m
        // spacing and 10.6 m offset the closest point stays 9 m out,
        // clear of the kerb.
        private static void BuildAdBoardLining(Transform parent, TrackData data)
        {
            Material[] mats =
            {
                MaterialWithTexture(BillboardTexture(
                    new Color(0.82f, 0.06f, 0.09f)), 1f, 1f, 0.5f),
                MaterialWithTexture(BillboardTexture(
                    new Color(0.96f, 0.96f, 0.94f)), 1f, 1f, 0.5f),
                MaterialWithTexture(BillboardTexture(
                    new Color(0.07f, 0.12f, 0.34f)), 1f, 1f, 0.5f),
                MaterialWithTexture(BillboardTexture(
                    new Color(0.06f, 0.06f, 0.08f)), 1f, 1f, 0.5f)
            };
            MeshBatch[] batches = new MeshBatch[mats.Length];
            for (int i = 0; i < mats.Length; i++)
                batches[i] = GetBatch(mats[i], "Ad Boards", false);
            MeshBatch rail = GetBatch(Flat(new Color(0.10f, 0.11f, 0.14f)),
                "Ad Board Rails", false);

            const float spacing = 11f;
            int count = Mathf.FloorToInt(data.Length / spacing);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos, tangent;
                data.Sample(i * spacing + spacing * 0.5f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    // Skip the pit-lane frontage (north side of the
                    // straight) so the garage doors stay clear.
                    float d = i * spacing;
                    if (sgn < 0 && (d < 128f || d > data.Length - 34f))
                        continue;
                    Vector3 bp = pos + side * (10.6f * sgn);
                    // Base buried through the runoff, top rail strip
                    // for a continuous sponsor line.
                    batches[(i + (sgn > 0 ? 1 : 0)) % mats.Length].AddBox(
                        bp + Vector3.up * 0.52f,
                        new Vector3(0.35f, 1.64f, spacing - 0.9f), yaw);
                    rail.AddBox(bp + Vector3.up * 1.39f,
                        new Vector3(0.44f, 0.10f, spacing - 0.9f), yaw);
                }
            }
        }

        // ---- Ferris wheel landmark ----

        // Suzuka-style Ferris wheel, slowly turning, cabins upright.
        // Placed east beyond Turn 1 so it sits in the background of
        // the main-straight chase view, clear of the Turn 1 stand.
        private static void BuildFerrisWheel(Transform parent)
        {
            GameObject root = new GameObject("Ferris Wheel");
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(295f, 0f, 85f);
            root.transform.rotation = Quaternion.Euler(0f, 72f, 0f);
            const float radius = 44f;
            const float hubHeight = 52f;
            // Pale steel with a slight emission lift so the rim reads
            // as a bright silhouette against the sky.
            Material steel = EmissionMat(new Color(0.94f, 0.95f, 0.98f),
                new Color(0.22f, 0.23f, 0.25f));
            Material steelDark = EmissionMat(new Color(0.55f, 0.58f, 0.65f),
                new Color(0.10f, 0.11f, 0.12f));

            GameObject wheel = new GameObject("Wheel");
            wheel.transform.SetParent(root.transform, false);
            wheel.transform.localPosition = new Vector3(0f, hubHeight, 0f);

            // Rim segments, spokes and an inner rim ring.
            const int segments = 28;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float a2 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 p1 = new Vector3(Mathf.Cos(a) * radius,
                    Mathf.Sin(a) * radius, 0f);
                Vector3 p2 = new Vector3(Mathf.Cos(a2) * radius,
                    Mathf.Sin(a2) * radius, 0f);
                Beam(wheel.transform, p1, p2, 0.75f, steel);
                Beam(wheel.transform, Vector3.zero, p1, 0.30f, steelDark);
                Beam(wheel.transform, p1 * 0.82f, p2 * 0.82f, 0.38f, steelDark);
                // Diagonal brace from inner rim to the next spoke.
                Beam(wheel.transform, p1 * 0.82f, p2, 0.18f, steelDark);
            }
            // Hub with cap discs.
            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Wheel Hub";
            hub.transform.SetParent(wheel.transform, false);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hub.transform.localScale = new Vector3(4.2f, 2.0f, 4.2f);
            hub.GetComponent<MeshRenderer>().sharedMaterial = steelDark;
            Object.Destroy(hub.GetComponent<Collider>());
            for (int s = -1; s <= 1; s += 2)
            {
                GameObject cap = GameObject.CreatePrimitive(
                    PrimitiveType.Cylinder);
                cap.name = "Hub Cap";
                cap.transform.SetParent(wheel.transform, false);
                cap.transform.localPosition = new Vector3(0f, 0f, 2.1f * s);
                cap.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                cap.transform.localScale = new Vector3(2.2f, 0.35f, 2.2f);
                cap.GetComponent<MeshRenderer>().sharedMaterial =
                    Flat(new Color(0.82f, 0.08f, 0.09f));
                Object.Destroy(cap.GetComponent<Collider>());
            }

            // Cabins (kept upright by the spinner).
            Color[] cabinColors =
            {
                new Color(0.88f, 0.16f, 0.18f), new Color(0.97f, 0.96f, 0.93f),
                new Color(0.20f, 0.38f, 0.72f), new Color(0.95f, 0.70f, 0.20f)
            };
            const int cabins = 16;
            Transform[] cabinTransforms = new Transform[cabins];
            float[] cabinAngles = new float[cabins];
            for (int i = 0; i < cabins; i++)
            {
                float a = i / (float)cabins * Mathf.PI * 2f;
                cabinAngles[i] = a;
                GameObject cabin = new GameObject("Cabin");
                cabin.transform.SetParent(root.transform, false);
                Box(cabin.transform, "Cabin Body", new Vector3(0f, -2.8f, 0f),
                    new Vector3(4.4f, 3.8f, 3.8f), 0f,
                    Flat(cabinColors[i % cabinColors.Length]));
                Box(cabin.transform, "Cabin Glass", new Vector3(0f, -2.1f, 0f),
                    new Vector3(4.6f, 1.4f, 4.0f), 0f,
                    FlatGloss(new Color(0.45f, 0.62f, 0.78f), 0.9f, 0.1f),
                    false);
                Box(cabin.transform, "Cabin Roof", new Vector3(0f, -0.82f, 0f),
                    new Vector3(4.7f, 0.28f, 4.1f), 0f,
                    Flat(new Color(0.92f, 0.92f, 0.90f)));
                Box(cabin.transform, "Cabin Hanger", new Vector3(0f, -0.5f, 0f),
                    new Vector3(0.35f, 1.5f, 0.35f), 0f, steelDark);
                cabinTransforms[i] = cabin.transform;
            }
            // Support legs (buried at the base), cross braces, plaza
            // and a low station building beside the wheel plane.
            Beam(root.transform, new Vector3(-18f, -0.4f, 0f),
                new Vector3(0f, hubHeight, 0f), 1.4f, steel);
            Beam(root.transform, new Vector3(18f, -0.4f, 0f),
                new Vector3(0f, hubHeight, 0f), 1.4f, steel);
            Beam(root.transform, new Vector3(0f, -0.4f, -12f),
                new Vector3(0f, hubHeight, 0f), 1.0f, steelDark);
            Beam(root.transform, new Vector3(-9f, 26f, 0f),
                new Vector3(9f, 26f, 0f), 0.5f, steelDark);
            Beam(root.transform, new Vector3(0f, 26f, -6f),
                new Vector3(-9f, 26f, 0f), 0.4f, steelDark);
            Beam(root.transform, new Vector3(0f, 26f, -6f),
                new Vector3(9f, 26f, 0f), 0.4f, steelDark);
            Box(root.transform, "Wheel Plaza", new Vector3(0f, 0.02f, 0f),
                new Vector3(52f, 0.4f, 38f), 0f,
                MaterialWithTexture(ConcreteTexture(), 6f, 4f, 0.1f), false);
            Box(root.transform, "Wheel Base", new Vector3(0f, 1.0f, 0f),
                new Vector3(40f, 2.8f, 18f), 0f,
                Flat(new Color(0.74f, 0.73f, 0.70f)));
            Box(root.transform, "Wheel Station", new Vector3(0f, 1.5f, 13f),
                new Vector3(16f, 3.0f, 8f), 0f,
                Flat(new Color(0.93f, 0.92f, 0.90f)));
            Box(root.transform, "Station Roof", new Vector3(0f, 3.15f, 13f),
                new Vector3(17f, 0.3f, 9f), 0f,
                Flat(new Color(0.82f, 0.08f, 0.09f)));
            Box(root.transform, "Station Glass", new Vector3(0f, 1.9f, 17.05f),
                new Vector3(13f, 1.6f, 0.2f), 0f,
                FlatGloss(new Color(0.30f, 0.46f, 0.62f), 0.9f, 0.1f), false);

            FerrisWheelSpinner spinner = root.AddComponent<FerrisWheelSpinner>();
            spinner.Wheel = wheel.transform;
            spinner.Cabins = cabinTransforms;
            spinner.CabinAngles = cabinAngles;
            spinner.Radius = radius;
            spinner.HubHeight = hubHeight;
        }

        // Box beam between two local points.
        private static void Beam(Transform parent, Vector3 from, Vector3 to,
            float thickness, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Beam";
            go.transform.SetParent(parent, false);
            Vector3 mid = (from + to) * 0.5f;
            go.transform.localPosition = mid;
            go.transform.localRotation =
                Quaternion.FromToRotation(Vector3.up, (to - from).normalized);
            go.transform.localScale =
                new Vector3(thickness, Vector3.Distance(from, to), thickness);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
        }

        // Soft clouds: crossed pairs of transparent quads with a
        // gaussian-puff alpha texture, high above the circuit. One
        // shared material/texture; 11 clouds x 2 quads is cheap.
        private static void BuildClouds(Transform parent)
        {
            Material mat = NewStandardMaterial("StandardTransparent");
            mat.mainTexture = CloudTexture();
            mat.color = new Color(1f, 1f, 1f, 0.92f);
            mat.SetFloat("_Glossiness", 0f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_Mode", 3f);
            mat.SetInt("_SrcBlend",
                (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend",
                (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.renderQueue = 2900;

            Random.InitState(4242);
            for (int i = 0; i < 11; i++)
            {
                Vector3 center = new Vector3(
                    Random.Range(-320f, 520f), Random.Range(118f, 175f),
                    Random.Range(-260f, 420f));
                // Keep a few clouds in the main-straight backdrop.
                if (i < 3)
                    center = new Vector3(260f + i * 150f,
                        128f + i * 16f, 40f + i * 85f);
                float w = Random.Range(95f, 165f);
                float h = w * Random.Range(0.26f, 0.34f);
                float yaw = Random.Range(0f, 180f);
                for (int k = 0; k < 2; k++)
                {
                    GameObject quad = GameObject.CreatePrimitive(
                        PrimitiveType.Quad);
                    quad.name = "Cloud";
                    quad.transform.SetParent(parent, false);
                    quad.transform.position = center;
                    quad.transform.rotation =
                        Quaternion.Euler(0f, yaw + k * 90f, 0f);
                    quad.transform.localScale = new Vector3(w, h, 1f);
                    MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = mat;
                    renderer.shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    Object.Destroy(quad.GetComponent<Collider>());
                }
            }
        }

        // ---- Procedural textures (cached, no external assets) ----

        private static Texture2D MakeTexture(int size,
            System.Func<int, int, Color> pixel)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, pixel(x, y));
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            return tex;
        }

        private static float[,] NoiseField(int size, int seed)
        {
            Random.InitState(seed);
            float[,] noise = new float[size, size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                noise[x, y] = Random.value;
            return noise;
        }

        private static Texture2D asphaltTexture;

        // Asphalt with the white edge lines and the dark rubbered
        // racing line baked in (u = across the 14 m width), polished
        // wheel tracks, marbles off line, patch seams and cracks.
        private static Texture2D AsphaltTexture()
        {
            if (asphaltTexture != null) return asphaltTexture;
            const int s = 512;
            float[,] noise = NoiseField(s, 7);
            asphaltTexture = MakeTexture(s, (x, y) =>
            {
                float u = x / (float)s;
                float n = noise[x, y] * 0.6f +
                          noise[(x / 4) * 4 % s, (y / 4) * 4 % s] * 0.4f;
                float v = 0.135f + n * 0.11f;
                if (noise[(x + 97) % s, (y + 53) % s] > 0.93f) v += 0.10f;
                // Resurfacing patches (large cells, slight tone shift).
                float patch = Hash01((x / 170) * 3.1f + (y / 170) * 7.7f);
                v *= 0.94f + patch * 0.12f;
                if (y % 256 < 2) v *= 0.8f;
                if (noise[(x + 31) % s, (y + 7) % s] > 0.985f) v *= 0.55f;
                // Rubbered racing line through the middle.
                float band = Mathf.Exp(-Mathf.Pow((u - 0.5f) / 0.30f, 2f));
                v *= 1f - band * 0.30f;
                // Polished wheel tracks either side of centre.
                float tracks = Mathf.Exp(-Mathf.Pow((u - 0.36f) / 0.09f, 2f)) +
                               Mathf.Exp(-Mathf.Pow((u - 0.64f) / 0.09f, 2f));
                v *= 1f - tracks * 0.14f;
                // Loose marbles off the racing line.
                float marbles = Mathf.Exp(-Mathf.Pow((u - 0.16f) / 0.07f, 2f)) +
                                Mathf.Exp(-Mathf.Pow((u - 0.84f) / 0.07f, 2f));
                if (noise[(x + 13) % s, (y + 71) % s] > 0.90f)
                    v += marbles * 0.08f;
                Color c = new Color(v, v, v + 0.018f);
                // Painted white edge lines with wear.
                if (u < 0.030f || u > 0.970f)
                {
                    float wear = 0.82f + noise[x, y] * 0.18f;
                    c = new Color(0.94f * wear, 0.94f * wear, 0.93f * wear);
                }
                else if (u < 0.040f || u > 0.960f)
                {
                    c *= 0.72f; // shadow line inside the paint
                }
                return c;
            });
            return asphaltTexture;
        }

        private static Texture2D grassTexture;

        private static Texture2D GrassTexture()
        {
            if (grassTexture != null) return grassTexture;
            const int s = 512;
            float[,] noise = NoiseField(s, 11);
            grassTexture = MakeTexture(s, (x, y) =>
            {
                // Mowing stripes plus noise and dry patches.
                float stripe = (x / 128) % 2 == 0 ? 0.045f : 0f;
                float v = noise[x, y] * 0.09f + stripe;
                float dry = Hash01((x / 128) * 5.3f + (y / 128) * 9.1f);
                Color c = new Color(0.23f + v * 0.7f, 0.36f + v,
                    0.14f + v * 0.5f);
                if (dry > 0.78f)
                    c = Color.Lerp(c, new Color(0.42f, 0.40f, 0.20f), 0.35f);
                return c;
            });
            return grassTexture;
        }

        private static Texture2D runoffTexture;

        // Blue/white painted runoff with a white inner border line.
        private static Texture2D RunoffTexture()
        {
            if (runoffTexture != null) return runoffTexture;
            runoffTexture = MakeTexture(256, (x, y) =>
            {
                if (x < 10) return new Color(0.93f, 0.93f, 0.92f);
                bool blue = ((x / 64) + (y / 64)) % 2 == 0;
                float v = ((x * 3 + y * 7) % 13) / 13f * 0.05f;
                float wear = ((x * 5 + y * 11) % 23) / 23f * 0.06f;
                return blue
                    ? new Color(0.13f + v - wear, 0.42f + v - wear,
                        0.62f + v - wear)
                    : new Color(0.78f + v - wear, 0.80f + v - wear,
                        0.82f + v - wear);
            });
            return runoffTexture;
        }

        private static Texture2D kerbTexture;

        private static Texture2D KerbTexture()
        {
            if (kerbTexture != null) return kerbTexture;
            kerbTexture = MakeTexture(256, (x, y) =>
            {
                // Red/white blocks along the kerb (v axis), grooved
                // joints, white inner stripe, scuffed wear.
                if (x < 18) return new Color(0.92f, 0.92f, 0.91f);
                if (y % 64 < 3) return new Color(0.16f, 0.16f, 0.17f);
                bool red = (y / 64) % 2 == 0;
                float wear = ((x * 5 + y * 11) % 19) / 19f * 0.09f;
                float shade = 0.92f + x / 256f * 0.08f;
                Color c = red
                    ? new Color(0.82f - wear, 0.07f, 0.08f)
                    : new Color(0.94f - wear, 0.94f - wear, 0.95f - wear);
                return c * shade;
            });
            return kerbTexture;
        }

        private static Texture2D gravelTexture;

        private static Texture2D GravelTexture()
        {
            if (gravelTexture != null) return gravelTexture;
            const int s = 128;
            float[,] noise = NoiseField(s, 41);
            gravelTexture = MakeTexture(s, (x, y) =>
            {
                float n = noise[x, y];
                float stone = noise[(x / 3) * 3 % s, (y / 3) * 3 % s];
                float v = 0.42f + stone * 0.30f + n * 0.10f;
                return new Color(v, v * 0.92f, v * 0.78f);
            });
            return gravelTexture;
        }

        private static Texture2D concreteTexture;

        private static Texture2D ConcreteTexture()
        {
            if (concreteTexture != null) return concreteTexture;
            const int s = 128;
            float[,] noise = NoiseField(s, 53);
            concreteTexture = MakeTexture(s, (x, y) =>
            {
                float v = 0.68f + noise[x, y] * 0.10f;
                if (x % 64 < 2 || y % 64 < 2) v *= 0.78f;
                if (noise[(x + 41) % s, (y + 17) % s] > 0.97f) v *= 0.85f;
                return new Color(v, v, v * 1.02f);
            });
            return concreteTexture;
        }

        private static Texture2D canopyTexture;

        // Leaf-noise multiply texture for tree canopies.
        private static Texture2D CanopyTexture()
        {
            if (canopyTexture != null) return canopyTexture;
            const int s = 256;
            float[,] noise = NoiseField(s, 67);
            canopyTexture = MakeTexture(s, (x, y) =>
            {
                float clump = noise[(x / 8) * 8 % s, (y / 8) * 8 % s];
                float leaf = noise[x, y];
                float v = 0.55f + clump * 0.55f + leaf * 0.35f;
                if (leaf > 0.93f) v += 0.35f; // sunlit leaf tips
                return new Color(v * 0.85f, v, v * 0.85f);
            });
            return canopyTexture;
        }

        private static Texture2D barkTexture;

        private static Texture2D BarkTexture()
        {
            if (barkTexture != null) return barkTexture;
            const int s = 128;
            float[,] noise = NoiseField(s, 71);
            barkTexture = MakeTexture(s, (x, y) =>
            {
                float streak = noise[(x / 3) * 3 % s, (y / 16) * 16 % s];
                float v = 0.55f + streak * 0.55f + noise[x, y] * 0.15f;
                return new Color(v, v * 0.88f, v * 0.74f);
            });
            return barkTexture;
        }

        private static Texture2D tyreTexture;

        // Greyscale tread/sidewall, tinted red or white per stack.
        private static Texture2D TyreTexture()
        {
            if (tyreTexture != null) return tyreTexture;
            tyreTexture = MakeTexture(128, (x, y) =>
            {
                float v = 0.88f;
                // Tread blocks around the circumference (u axis).
                if (x % 16 < 3) v *= 0.62f;
                if ((x + 8) % 16 < 2) v *= 0.78f;
                // Sidewall rings (v near the profile ends).
                if (y < 13 || y > 115) v *= 0.80f;
                if (y > 20 && y < 24 || y > 104 && y < 108) v *= 1.08f;
                float wear = ((x * 7 + y * 3) % 17) / 17f * 0.08f;
                v -= wear;
                return new Color(v, v, v);
            });
            return tyreTexture;
        }

        private static Texture2D roofTexture;

        private static Texture2D RoofTexture()
        {
            if (roofTexture != null) return roofTexture;
            roofTexture = MakeTexture(128, (x, y) =>
            {
                float v = 0.94f;
                if (x % 32 < 2) v *= 0.82f;   // panel seams
                if (y % 64 < 2) v *= 0.88f;
                v -= ((x * 3 + y * 5) % 11) / 11f * 0.03f;
                return new Color(v, v, v * 1.01f);
            });
            return roofTexture;
        }

        private static Texture2D garageTexture;

        // Slatted roller door with a window strip, tinted per bay.
        private static Texture2D GarageTexture()
        {
            if (garageTexture != null) return garageTexture;
            garageTexture = MakeTexture(256, (x, y) =>
            {
                if (y > 196 && y < 232)
                {
                    if (x % 42 < 4) return new Color(0.35f, 0.37f, 0.40f);
                    return new Color(0.55f, 0.72f, 0.88f);
                }
                float v = 0.92f;
                if (y % 22 < 3) v *= 0.66f;    // slat grooves
                if (y < 18) v *= 0.55f;        // kick plate
                if (x % 128 < 3) v *= 0.80f;   // centre seam
                return new Color(v, v, v);
            });
            return garageTexture;
        }

        private static Texture2D checkerTexture;

        private static Texture2D CheckerTexture()
        {
            if (checkerTexture != null) return checkerTexture;
            checkerTexture = MakeTexture(64, (x, y) =>
                ((x / 16) + (y / 16)) % 2 == 0 ? Color.black : Color.white);
            return checkerTexture;
        }

        private static Texture2D crowdTexture;

        private static Texture2D CrowdTexture()
        {
            if (crowdTexture != null) return crowdTexture;
            Random.InitState(23);
            const int s = 512;
            Color[,] dots = new Color[s / 4, s / 4];
            // Bright, high-contrast clothing with plenty of light
            // shirts so the banks read as a sunlit crowd from
            // distance.
            Color[] palette =
            {
                new Color(0.97f, 0.96f, 0.94f), new Color(0.97f, 0.96f, 0.94f),
                new Color(0.92f, 0.88f, 0.80f), new Color(0.80f, 0.14f, 0.16f),
                new Color(0.22f, 0.36f, 0.72f), new Color(0.95f, 0.76f, 0.24f),
                new Color(0.92f, 0.62f, 0.52f), new Color(0.30f, 0.62f, 0.52f),
                new Color(0.96f, 0.52f, 0.20f), new Color(0.62f, 0.72f, 0.88f),
                new Color(0.24f, 0.24f, 0.30f), new Color(0.85f, 0.30f, 0.42f)
            };
            for (int y = 0; y < s / 4; y++)
            for (int x = 0; x < s / 4; x++)
                dots[x, y] = palette[Random.Range(0, palette.Length)];
            crowdTexture = MakeTexture(s, (x, y) =>
            {
                // Seat rows, stair aisles and a horizontal walkway.
                if (y % 128 < 12) return new Color(0.62f, 0.66f, 0.74f);
                if (x % 128 < 14) return new Color(0.52f, 0.56f, 0.65f);
                if (y % 32 < 3) return new Color(0.42f, 0.45f, 0.52f);
                Color c = dots[x / 4, y / 4];
                // Head dot above shoulders in each seat cell.
                int cellY = y % 32;
                int cellX = x % 16;
                if (cellY > 20 && cellY < 29 && cellX > 4 && cellX < 12)
                    c = new Color(0.90f, 0.72f, 0.58f);
                float shade = 0.92f + (y % 32) / 32f * 0.13f;
                return c * shade;
            });
            return crowdTexture;
        }

        private static Texture2D pitTexture;

        private static Texture2D PitTexture()
        {
            if (pitTexture != null) return pitTexture;
            const int s = 512;
            pitTexture = MakeTexture(s, (x, y) =>
            {
                // Glass curtain wall with mullions and sky reflection.
                if (y > 236)
                {
                    if (x % 64 < 5 || y % 68 < 5)
                        return new Color(0.15f, 0.17f, 0.21f);
                    float refl = 0.5f + 0.5f * Mathf.Sin((x + y) * 0.022f);
                    float lit = ((x / 64) * 7 + (y / 68) * 3) % 5 == 0
                        ? 0.10f : 0f;
                    return new Color(0.26f + refl * 0.20f + lit,
                        0.44f + refl * 0.18f + lit, 0.66f + refl * 0.14f);
                }
                if (y > 208) return new Color(0.72f, 0.07f, 0.10f);
                if (y > 124)
                {
                    if (x % 84 < 5) return new Color(0.43f, 0.46f, 0.52f);
                    if (y % 62 < 4) return new Color(0.62f, 0.65f, 0.70f);
                    return new Color(0.84f, 0.86f, 0.89f);
                }
                return new Color(0.58f, 0.61f, 0.67f);
            });
            return pitTexture;
        }

        // Sponsor-board graphics: bold colour field, logo block and
        // text-like bars. Original artwork, no real brand logos.
        private static readonly Dictionary<Color, Texture2D> BillboardCache =
            new Dictionary<Color, Texture2D>();

        private static Texture2D BillboardTexture(Color baseColor)
        {
            Texture2D cached;
            if (BillboardCache.TryGetValue(baseColor, out cached)) return cached;
            const int w = 512;
            const int h = 256;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            Color light = Color.Lerp(baseColor, Color.white, 0.75f);
            Color dark = Color.Lerp(baseColor, Color.black, 0.45f);
            // On pale/white boards the graphics must be dark ink, or
            // the white logo/text vanishes into the field.
            bool pale = baseColor.r * 0.3f + baseColor.g * 0.59f +
                        baseColor.b * 0.11f > 0.68f;
            Color ink = pale ? new Color(0.08f, 0.14f, 0.38f) : Color.white;
            Color subInk = pale ? new Color(0.82f, 0.07f, 0.10f) : light;
            Color logoField = pale ? new Color(0.82f, 0.07f, 0.10f)
                                   : Color.white;
            // Vary the layout a little per colour so the lining does
            // not look like one board photocopied around the lap.
            float variant = Hash01(baseColor.r * 91f + baseColor.g * 57f +
                                   baseColor.b * 31f);
            float diagAt = 0.62f + variant * 0.18f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = baseColor;
                float diag = (x - y * 0.8f) / w;
                if (diag > diagAt + 0.06f) c = pale ? ink : dark;
                else if (diag > diagAt) c = subInk;
                // Logo block.
                if (x > 36 && x < 132 && y > 68 && y < 188)
                {
                    c = logoField;
                    if (x > 56 && x < 112 && y > 96 && y < 160 &&
                        ((x - 56) / 18) % 2 == 0)
                        c = Color.white;
                }
                // Headline text bars.
                if (y > 88 && y < 132 && x > 164 && x < 456 &&
                    ((x - 164) / 26) % 2 == 0)
                    c = ink;
                if (y > 152 && y < 180 && x > 164 && x < 380 &&
                    ((x - 164) / 18) % 2 == 0)
                    c = subInk;
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            BillboardCache[baseColor] = tex;
            return tex;
        }

        private static Texture2D cloudTexture;

        private static Texture2D CloudTexture()
        {
            if (cloudTexture != null) return cloudTexture;
            const int w = 256;
            const int h = 128;
            // Puff centres (x, y, radius) in texture space.
            float[,] puffs =
            {
                { 0.30f, 0.42f, 0.20f }, { 0.46f, 0.55f, 0.26f },
                { 0.62f, 0.48f, 0.23f }, { 0.76f, 0.40f, 0.17f },
                { 0.38f, 0.34f, 0.16f }, { 0.56f, 0.36f, 0.18f }
            };
            cloudTexture = new Texture2D(w, h, TextureFormat.RGBA32, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float v = y / (float)h;
                float density = 0f;
                for (int p = 0; p < puffs.GetLength(0); p++)
                {
                    float dx = (u - puffs[p, 0]) / puffs[p, 2];
                    float dy = (v - puffs[p, 1]) / (puffs[p, 2] * 0.62f);
                    density += Mathf.Exp(-(dx * dx + dy * dy) * 2.4f);
                }
                float alpha = Mathf.Clamp01((density - 0.22f) * 1.5f);
                // Bright tops, faint warm-grey bellies.
                Color c = Color.Lerp(new Color(0.86f, 0.87f, 0.90f),
                    Color.white, Mathf.Clamp01(v * 1.3f));
                c.a = alpha * 0.88f;
                cloudTexture.SetPixel(x, y, c);
            }
            cloudTexture.wrapMode = TextureWrapMode.Clamp;
            cloudTexture.filterMode = FilterMode.Trilinear;
            cloudTexture.Apply();
            return cloudTexture;
        }

        private static Texture2D fenceTexture;

        private static Texture2D FenceTexture()
        {
            if (fenceTexture != null) return fenceTexture;
            const int s = 128;
            fenceTexture = new Texture2D(s, s, TextureFormat.RGBA32, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                bool wire = (x % 8 < 2) || (y % 8 < 2) ||
                            ((x + y) % 16 < 2) || ((x - y + s) % 16 < 2);
                fenceTexture.SetPixel(x, y, wire
                    ? new Color(0.30f, 0.33f, 0.38f, 0.95f)
                    : new Color(0.30f, 0.33f, 0.38f, 0.03f));
            }
            fenceTexture.wrapMode = TextureWrapMode.Repeat;
            fenceTexture.filterMode = FilterMode.Trilinear;
            fenceTexture.anisoLevel = 8;
            fenceTexture.Apply();
            return fenceTexture;
        }
    }

    public class FerrisWheelSpinner : MonoBehaviour
    {
        public Transform Wheel;
        public Transform[] Cabins;
        public float[] CabinAngles;
        public float Radius;
        public float HubHeight;
        private float angle;

        private void Update()
        {
            angle += Time.deltaTime * 2.2f; // degrees per second, gentle
            if (Wheel != null)
                Wheel.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (Cabins == null) return;
            float rad = angle * Mathf.Deg2Rad;
            for (int i = 0; i < Cabins.Length; i++)
            {
                float a = CabinAngles[i] + rad;
                Cabins[i].localPosition = new Vector3(
                    Mathf.Cos(a) * Radius, HubHeight + Mathf.Sin(a) * Radius, 0f);
            }
        }
    }
}
