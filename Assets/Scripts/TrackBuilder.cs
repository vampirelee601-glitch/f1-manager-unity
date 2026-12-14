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
    /// Procedural Suzuka-inspired circuit: main straight, first corner,
    /// esses, grandstands, pit building, fencing, billboards and trees.
    /// </summary>
    public static class TrackBuilder
    {
        public static TrackData Build(Transform parent)
        {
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
            // Runoff, then asphalt, then kerbs on both edges.
            Ribbon(parent, centerline, -13f, 13f, 0.01f,
                MaterialWithTexture(RunoffTexture(), 3f, 3f));
            Ribbon(parent, centerline, -7f, 7f, 0.03f,
                MaterialWithTexture(AsphaltTexture(), 1f, 1f, 0.68f));
            Ribbon(parent, centerline, -8.1f, -7f, 0.045f,
                MaterialWithTexture(KerbTexture(), 1f, 6f));
            Ribbon(parent, centerline, 7f, 8.1f, 0.045f,
                MaterialWithTexture(KerbTexture(), 1f, 6f));
            // Dark rubbered-in racing line through the middle.
            Ribbon(parent, centerline, -2.6f, 2.6f, 0.038f,
                MaterialWithTexture(RacingLineTexture(), 1f, 1f, 0.5f));
            // White edge lines.
            Ribbon(parent, centerline, -7.15f, -6.85f, 0.05f, Flat(Color.white));
            Ribbon(parent, centerline, 6.85f, 7.15f, 0.05f, Flat(Color.white));

            BuildStartStraightFurniture(parent, data);
            BuildScenery(parent, data);
            BuildAdBoardLining(parent, data);
            BuildFerrisWheel(parent);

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
            // Suzuka-inspired control loop (not survey geometry).
            Vector2[] control =
            {
                new Vector2(-70f, 0f), new Vector2(10f, 0f),
                new Vector2(95f, 2f), new Vector2(165f, 14f),
                new Vector2(215f, 48f), new Vector2(232f, 98f),
                new Vector2(205f, 142f), new Vector2(158f, 158f),
                new Vector2(112f, 142f), new Vector2(72f, 162f),
                new Vector2(24f, 152f), new Vector2(-24f, 122f),
                new Vector2(-52f, 78f), new Vector2(-58f, 34f)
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

        private static void Ribbon(Transform parent, List<Vector3> centerline,
            float leftOffset, float rightOffset, float height, Material material)
        {
            int n = centerline.Count;
            Vector3[] verts = new Vector3[n * 2];
            Vector2[] uvs = new Vector2[n * 2];
            int[] tris = new int[n * 6];
            float distance = 0f;

            for (int i = 0; i < n; i++)
            {
                Vector3 p = centerline[i];
                Vector3 next = centerline[(i + 1) % n];
                Vector3 tangent = (next - p).normalized;
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                verts[i * 2] = p + side * leftOffset + Vector3.up * height;
                verts[i * 2 + 1] = p + side * rightOffset + Vector3.up * height;
                uvs[i * 2] = new Vector2(0f, distance * 0.08f);
                uvs[i * 2 + 1] = new Vector2(1f, distance * 0.08f);
                distance += Vector3.Distance(p, next);

                int a = i * 2;
                int b = i * 2 + 1;
                int c = ((i + 1) % n) * 2;
                int d = ((i + 1) % n) * 2 + 1;
                int o = i * 6;
                tris[o] = a; tris[o + 1] = c; tris[o + 2] = b;
                tris[o + 3] = b; tris[o + 4] = c; tris[o + 5] = d;
            }

            Mesh mesh = new Mesh { name = "TrackRibbon" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject("Track Ribbon");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static void BuildGround(Transform parent)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Grass";
            ground.transform.SetParent(parent, false);
            ground.transform.position = new Vector3(80f, -0.05f, 75f);
            ground.transform.localScale = new Vector3(90f, 1f, 70f);
            Material mat = MaterialWithTexture(GrassTexture(), 70f, 70f, 0.08f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Object.Destroy(ground.GetComponent<Collider>());
        }

        private static void BuildStartStraightFurniture(Transform parent, TrackData data)
        {
            // Main grandstand opposite the pits (south side, front facing
            // +Z toward the track), like the reference footage. Big and
            // tall so it fills the right of the main-straight chase view;
            // a second stand continues the line toward Turn 1. (The north
            // side is the pit building, so no stand can go opposite.)
            Grandstand(parent, new Vector3(22f, 0f, -32f), 0f, 168f, 1.38f);
            Grandstand(parent, new Vector3(164f, 0f, -37f), -10f, 96f, 1.25f);
            Grandstand(parent, new Vector3(238f, 0f, 105f), 105f, 84f, 1.2f);

            // Pit building with glass facade and roof.
            GameObject pit = Box(parent, "Pit Building",
                new Vector3(25f, 7f, 30f), new Vector3(130f, 14f, 16f), 0f,
                MaterialWithTexture(PitTexture(), 4f, 1f, 0.6f));
            Box(parent, "Pit Roof", new Vector3(25f, 15f, 30f),
                new Vector3(136f, 1.2f, 20f), 0f, Flat(new Color(0.16f, 0.18f, 0.22f)));
            Box(parent, "Pit Wall", new Vector3(25f, 0.6f, 18f),
                new Vector3(130f, 1.2f, 0.6f), 0f, Flat(Color.white));
            if (pit == null) return;
            // Garage doors, balcony rail and signage band on the pit facade.
            for (int i = 0; i < 11; i++)
            {
                float gx = -32f + i * 11.4f;
                Box(parent, "Garage Door", new Vector3(gx, 2.4f, 21.7f),
                    new Vector3(9f, 4.8f, 0.35f), 0f,
                    Flat(i % 2 == 0 ? new Color(0.10f, 0.11f, 0.14f)
                                     : new Color(0.55f, 0.06f, 0.08f)));
                Box(parent, "Garage Sign", new Vector3(gx, 5.6f, 21.7f),
                    new Vector3(9f, 1.1f, 0.35f), 0f, Flat(Color.white));
            }
            Box(parent, "Pit Balcony", new Vector3(25f, 9.2f, 20.8f),
                new Vector3(132f, 0.5f, 3.2f), 0f, Flat(new Color(0.20f, 0.22f, 0.27f)));
            Box(parent, "Pit Signage", new Vector3(25f, 13.2f, 21.8f),
                new Vector3(90f, 2.2f, 0.4f), 0f,
                MaterialWithTexture(BillboardTexture(new Color(0.06f, 0.06f, 0.10f)), 3f, 1f));
            // Roof plant boxes.
            for (int i = 0; i < 6; i++)
                Box(parent, "Roof Unit", new Vector3(-25f + i * 20f, 16.2f, 32f),
                    new Vector3(7f, 1.4f, 6f), 0f, Flat(new Color(0.55f, 0.58f, 0.62f)));
            // Armco barriers + red/white blocks along the straight.
            for (int i = 0; i < 16; i++)
            {
                float bx = -55f + i * 14f;
                Box(parent, "Armco", new Vector3(bx, 0.75f, -11.6f),
                    new Vector3(13.6f, 0.55f, 0.25f), 0f,
                    Flat(new Color(0.78f, 0.80f, 0.84f)));
                Box(parent, "Barrier Block", new Vector3(bx, 0.45f, 12.6f),
                    new Vector3(6f, 0.9f, 0.8f), 0f,
                    Flat(i % 2 == 0 ? new Color(0.85f, 0.08f, 0.08f) : Color.white));
            }
            // Pit-lane box markings, cones and timing screens.
            for (int i = 0; i < 11; i++)
            {
                float gx = -32f + i * 11.4f;
                Box(parent, "Pit Box Line", new Vector3(gx, 0.06f, 15.5f),
                    new Vector3(8.6f, 0.03f, 0.35f), 0f, Flat(Color.white));
                Box(parent, "Pit Box Line", new Vector3(gx, 0.06f, 19.5f),
                    new Vector3(8.6f, 0.03f, 0.35f), 0f, Flat(Color.white));
            }
            for (int i = 0; i < 12; i++)
            {
                GameObject cone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cone.name = "Cone";
                cone.transform.SetParent(parent, false);
                cone.transform.position = new Vector3(-50f + i * 13f, 0.28f, 13.8f);
                cone.transform.localScale = new Vector3(0.34f, 0.28f, 0.34f);
                cone.GetComponent<MeshRenderer>().sharedMaterial =
                    Flat(new Color(0.82f, 0.38f, 0.10f));
                Object.Destroy(cone.GetComponent<Collider>());
            }
            for (int i = 0; i < 4; i++)
            {
                float sx = -30f + i * 36f;
                Box(parent, "Timing Screen Post", new Vector3(sx, 2.6f, 17.6f),
                    new Vector3(0.3f, 5.2f, 0.3f), 0f, Flat(Color.gray));
                Material screen = Flat(new Color(0.04f, 0.10f, 0.16f), "StandardEmission");
                screen.EnableKeyword("_EMISSION");
                screen.SetColor("_EmissionColor", new Color(0.10f, 0.35f, 0.55f));
                Box(parent, "Timing Screen", new Vector3(sx, 5.6f, 17.6f),
                    new Vector3(5.2f, 2.4f, 0.25f), 0f, screen);
            }
            // Floodlight pylons around the circuit.
            for (int i = 0; i < 8; i++)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(i * data.Length / 8f + 60f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Vector3 basePos = pos + side * (i % 2 == 0 ? 24f : -24f);
                Box(parent, "Floodlight Pole", basePos + Vector3.up * 11f,
                    new Vector3(0.45f, 22f, 0.45f), 0f, Flat(new Color(0.40f, 0.42f, 0.47f)));
                Material lampMat = Flat(new Color(0.92f, 0.94f, 0.96f), "StandardEmission");
                lampMat.EnableKeyword("_EMISSION");
                lampMat.SetColor("_EmissionColor", new Color(0.55f, 0.58f, 0.62f));
                Box(parent, "Floodlight Head", basePos + Vector3.up * 22.4f,
                    new Vector3(4.6f, 1.7f, 0.5f),
                    Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg, lampMat);
            }
            // Marshal posts with light panels.
            for (int i = 0; i < 6; i++)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(140f + i * data.Length / 6f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Vector3 mp = pos - side * 15.5f;
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                Box(parent, "Marshal Post", mp + Vector3.up * 1.5f,
                    new Vector3(3.2f, 3f, 2.4f), yaw, Flat(new Color(0.82f, 0.83f, 0.85f)));
                Box(parent, "Marshal Roof", mp + Vector3.up * 3.2f,
                    new Vector3(3.8f, 0.3f, 3f), yaw, Flat(new Color(0.68f, 0.10f, 0.12f)));
                Material panel = Flat(new Color(0.05f, 0.05f, 0.06f), "StandardEmission");
                panel.EnableKeyword("_EMISSION");
                panel.SetColor("_EmissionColor", new Color(0.15f, 0.45f, 0.15f));
                Box(parent, "Marshal Light", mp + side * 1.4f + Vector3.up * 2.2f,
                    new Vector3(1.5f, 0.9f, 0.2f), yaw, panel);
            }
            // Braking distance boards before Turn 1.
            for (int i = 0; i < 3; i++)
            {
                float bx = 150f - i * 28f;
                Box(parent, "Distance Board Post", new Vector3(bx, 1.1f, -12.4f),
                    new Vector3(0.22f, 2.2f, 0.22f), 0f, Flat(Color.gray));
                Box(parent, "Distance Board", new Vector3(bx, 2.6f, -12.4f),
                    new Vector3(2.6f, 1.6f, 0.18f), 0f,
                    MaterialWithTexture(BillboardTexture(new Color(0.08f, 0.08f, 0.10f)), 1f, 1f));
            }
            // Chequered start line.
            Box(parent, "Start Line", new Vector3(0f, 0.07f, 0f),
                new Vector3(2.2f, 0.04f, 14f), 0f,
                MaterialWithTexture(CheckerTexture(), 1f, 6f));

            // Extra grandstand at the esses for crowd depth in chase shots.
            Grandstand(parent, new Vector3(96f, 0f, 198f), 168f, 104f, 1.22f);
            // Catch fencing along the main straight.
            Fence(parent, new Vector3(-60f, 0f, -13f), new Vector3(178f, 0f, -12.5f));
            Fence(parent, new Vector3(-60f, 0f, 14f), new Vector3(150f, 0f, 16f));

            // Tall catch fencing wrapping Turn 1 and the esses (both sides),
            // like the reference shot's fence line running into the haze.
            for (int i = 0; i < 7; i++)
            {
                Vector3 p1, t1, p2, t2;
                data.Sample(190f + i * 58f, out p1, out t1);
                data.Sample(190f + (i + 1) * 58f, out p2, out t2);
                Vector3 s1 = new Vector3(t1.z, 0f, -t1.x);
                Vector3 s2 = new Vector3(t2.z, 0f, -t2.x);
                Fence(parent, p1 + s1 * 14.5f, p2 + s2 * 14.5f);
                Fence(parent, p1 - s1 * 14.5f, p2 - s2 * 14.5f);
            }
            // Trees behind the main-straight fence, but NOT in front of
            // the grandstand crowd (the old z=-25..-32 row hid it): a
            // tall backdrop row behind the stands plus dense clusters
            // flanking both ends of the stand line.
            for (int i = 0; i < 13; i++)
            {
                float tx = -66f + i * 21f;
                Tree(parent, new Vector3(tx, 0f, -56f - (i % 3) * 5f),
                    1.9f + (i % 4) * 0.28f);
            }
            for (int i = 0; i < 6; i++)
            {
                Tree(parent, new Vector3(-82f - i * 13f, 0f,
                    -22f - (i % 2) * 7f), 1.25f + (i % 3) * 0.22f);
                Tree(parent, new Vector3(222f + i * 12f, 0f,
                    -26f - (i % 2) * 8f), 1.2f + (i % 3) * 0.2f);
            }

            // Sponsor billboards.
            Color[] boardColors =
            {
                new Color(0.85f, 0.05f, 0.08f), new Color(0.05f, 0.25f, 0.85f),
                new Color(0.05f, 0.65f, 0.35f), new Color(0.95f, 0.75f, 0.05f),
                new Color(0.10f, 0.10f, 0.12f)
            };
            for (int i = 0; i < 10; i++)
            {
                float x = -45f + i * 24f;
                // Keep the grandstand frontage clear; big boards only
                // beyond the stand line toward Turn 1.
                if (x < 118f) continue;
                Billboard(parent, new Vector3(x, 0f, -18f), 0f,
                    boardColors[i % boardColors.Length]);
            }
            for (int i = 0; i < 6; i++)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(300f + i * 95f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                Billboard(parent, pos + side * 17f, Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg,
                    boardColors[(i + 2) % boardColors.Length]);
            }

            // Start lights gantry.
            Box(parent, "Gantry Left", new Vector3(0f, 4f, -9f),
                new Vector3(0.5f, 8f, 0.5f), 0f, Flat(Color.gray));
            Box(parent, "Gantry Right", new Vector3(0f, 4f, 9f),
                new Vector3(0.5f, 8f, 0.5f), 0f, Flat(Color.gray));
            Box(parent, "Gantry Beam", new Vector3(0f, 8f, 0f),
                new Vector3(0.6f, 0.8f, 19f), 0f, Flat(new Color(0.1f, 0.1f, 0.12f)));
            Box(parent, "Light Housing", new Vector3(-0.45f, 7.2f, 0f),
                new Vector3(0.5f, 1.1f, 8.6f), 0f, Flat(new Color(0.05f, 0.05f, 0.07f)));
            Box(parent, "Gantry Sign", new Vector3(0f, 9.0f, 0f),
                new Vector3(0.5f, 1.5f, 15f), 0f,
                MaterialWithTexture(BillboardTexture(new Color(0.06f, 0.06f, 0.10f)), 2f, 1f));
            for (int i = 0; i < 5; i++)
            {
                GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.name = "Start Light";
                lamp.transform.SetParent(parent, false);
                lamp.transform.position = new Vector3(-0.5f, 7.2f, -3.2f + i * 1.6f);
                lamp.transform.localScale = Vector3.one * 0.55f;
                Material lampMat = Flat(new Color(0.9f, 0.05f, 0.05f), "StandardEmission");
                lampMat.EnableKeyword("_EMISSION");
                lampMat.SetColor("_EmissionColor", new Color(0.8f, 0.02f, 0.02f));
                lamp.GetComponent<MeshRenderer>().sharedMaterial = lampMat;
                Object.Destroy(lamp.GetComponent<Collider>());
            }
        }

        private static void BuildScenery(Transform parent, TrackData data)
        {
            // Tyre walls at the first corner and esses.
            for (int i = 0; i < 26; i++)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(245f + i * 7f, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                TyreStack(parent, pos + side * 12.5f, i % 2 == 0);
            }

            // Dense tree line just behind the catch fencing around the
            // lap (skipping the pit/grandstand frontage on the main
            // straight and the Ferris wheel clearing), then a sparser
            // scatter further out with clearance from every part of
            // the ribbon so no tree lands on another section of track.
            Random.InitState(20261214);
            for (float d = 0f; d < data.Length; d += 24f)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(d + Random.Range(-5f, 5f), out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    if (Random.value < 0.22f) continue;
                    Vector3 tp = pos + side * (Random.Range(19f, 26f) * sgn);
                    if (tp.x > -85f && tp.x < 225f && tp.z > -52f && tp.z < 46f &&
                        pos.z > -6f && pos.z < 20f)
                        continue; // main-straight furniture zone
                    if (Vector3.Distance(tp, new Vector3(295f, 0f, 85f)) < 58f)
                        continue;
                    if (Vector3.Distance(tp, new Vector3(238f, 0f, 105f)) < 34f ||
                        Vector3.Distance(tp, new Vector3(96f, 0f, 198f)) < 40f)
                        continue;
                    Tree(parent, tp, Random.Range(0.95f, 1.55f));
                }
            }
            int planted = 0;
            for (int attempt = 0; attempt < 260 && planted < 64; attempt++)
            {
                Vector3 pos;
                Vector3 tangent;
                data.Sample(Random.Range(0f, data.Length), out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float offset = Random.Range(32f, 92f) *
                    (Random.value > 0.5f ? 1f : -1f);
                Vector3 tp = pos + side * offset;
                bool clear = true;
                for (int i = 0; i < data.Centerline.Count; i += 4)
                {
                    Vector3 c = data.Centerline[i];
                    float dx = c.x - tp.x;
                    float dz = c.z - tp.z;
                    if (dx * dx + dz * dz < 22f * 22f) { clear = false; break; }
                }
                if (!clear) continue;
                if (tp.x > -90f && tp.x < 230f && tp.z > -70f && tp.z < 48f)
                    continue;
                if (Vector3.Distance(tp, new Vector3(295f, 0f, 85f)) < 60f)
                    continue;
                Tree(parent, tp, Random.Range(0.85f, 1.7f));
                planted++;
            }

            BuildClouds(parent);

            // Distant hills.
            for (int i = 0; i < 7; i++)
            {
                GameObject hill = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hill.name = "Hill";
                hill.transform.SetParent(parent, false);
                float angle = i / 7f * Mathf.PI * 2f;
                hill.transform.position = new Vector3(
                    80f + Mathf.Cos(angle) * 430f, -28f, 75f + Mathf.Sin(angle) * 360f);
                hill.transform.localScale = new Vector3(260f, 70f, 180f);
                hill.GetComponent<MeshRenderer>().sharedMaterial =
                    Flat(i % 2 == 0 ? new Color(0.42f, 0.47f, 0.36f)
                                    : new Color(0.48f, 0.51f, 0.39f));
                Object.Destroy(hill.GetComponent<Collider>());
            }
        }

        private static void Grandstand(Transform parent, Vector3 pos, float yaw,
            float width, float heightScale = 1f)
        {
            GameObject root = new GameObject("Grandstand");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            // Vertical stretch only: taller crowd banks/roof/flags with
            // the same footprint and front line (local +Z faces track).
            root.transform.localScale = new Vector3(1f, heightScale, 1f);

            // Crowd material with a gentle emission lift (same texture)
            // so the banks read bright from the chase camera even when
            // the sun is on the far side of the stand.
            Material crowdMat = NewStandardMaterial("StandardEmission");
            crowdMat.mainTexture = CrowdTexture();
            crowdMat.mainTextureScale = new Vector2(width / 20f, 1.15f);
            crowdMat.SetFloat("_Glossiness", 0.05f);
            crowdMat.SetFloat("_Metallic", 0f);
            crowdMat.EnableKeyword("_EMISSION");
            crowdMat.SetTexture("_EmissionMap", CrowdTexture());
            crowdMat.SetColor("_EmissionColor", new Color(0.34f, 0.34f, 0.34f));

            // Three sloped crowd tiers with aisle texture.
            for (int tier = 0; tier < 3; tier++)
            {
                GameObject bank = Box(root.transform, "Crowd Tier",
                    new Vector3(0f, 3.2f + tier * 3.4f, 4.5f - tier * 4.2f),
                    new Vector3(width, 4.6f, 7.5f), 0f, crowdMat);
                bank.transform.localRotation = Quaternion.Euler(-24f, 0f, 0f);
                Box(root.transform, "Tier Fascia",
                    new Vector3(0f, 1.6f + tier * 3.4f, 7.6f - tier * 4.2f),
                    new Vector3(width, 1.0f, 0.4f), 0f,
                    Flat(tier == 1 ? new Color(0.85f, 0.07f, 0.10f)
                                   : new Color(0.16f, 0.20f, 0.34f)));
            }
            Box(root.transform, "Grandstand Base", new Vector3(0f, 1.4f, 5f),
                new Vector3(width, 2.8f, 12f), 0f, Flat(new Color(0.78f, 0.80f, 0.84f)));
            // Side walls.
            Box(root.transform, "Stand Side L", new Vector3(-width / 2f, 6f, 0f),
                new Vector3(0.8f, 12f, 16f), 0f, Flat(new Color(0.70f, 0.72f, 0.77f)));
            Box(root.transform, "Stand Side R", new Vector3(width / 2f, 6f, 0f),
                new Vector3(0.8f, 12f, 16f), 0f, Flat(new Color(0.70f, 0.72f, 0.77f)));
            // Sloped pale roof (slight emission so it pops against sky
            // and trees) with a deep signage fascia and support columns.
            Material roofMat = Flat(new Color(0.96f, 0.97f, 0.98f), "StandardEmission");
            roofMat.EnableKeyword("_EMISSION");
            roofMat.SetColor("_EmissionColor", new Color(0.16f, 0.17f, 0.18f));
            GameObject roof = Box(root.transform, "Grandstand Roof",
                new Vector3(0f, 15.2f, -0.5f), new Vector3(width + 9f, 0.6f, 22f), 0f,
                roofMat);
            roof.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            Box(root.transform, "Roof Fascia", new Vector3(0f, 13.9f, 9.4f),
                new Vector3(width + 9f, 2.7f, 0.5f), 0f,
                MaterialWithTexture(BillboardTexture(new Color(0.84f, 0.06f, 0.09f)), 5f, 1f));
            // Hanging sponsor banners between the front columns,
            // alternating red / white / navy fictional graphics.
            Color[] bannerColors =
            {
                new Color(0.84f, 0.06f, 0.09f), new Color(0.95f, 0.95f, 0.93f),
                new Color(0.08f, 0.14f, 0.36f)
            };
            int banners = Mathf.Max(3, Mathf.RoundToInt(width / 22f));
            for (int i = 0; i < banners; i++)
            {
                float x = -width / 2f + (i + 0.5f) * width / banners;
                Box(root.transform, "Stand Banner", new Vector3(x, 11.1f, 9.15f),
                    new Vector3(width / banners - 2.5f, 2.1f, 0.18f), 0f,
                    MaterialWithTexture(
                        BillboardTexture(bannerColors[i % bannerColors.Length]),
                        1f, 1f, 0.4f));
            }
            int posts = Mathf.Max(3, Mathf.RoundToInt(width / 18f));
            for (int i = 0; i <= posts; i++)
            {
                float x = -width / 2f + i * width / posts;
                Box(root.transform, "Roof Post", new Vector3(x, 7.5f, -8.5f),
                    new Vector3(0.55f, 15f, 0.55f), 0f, Flat(new Color(0.35f, 0.37f, 0.42f)));
            }
            // Front roof columns (slim, at the fascia line) + stair towers.
            for (int i = 0; i <= posts; i++)
            {
                float x = -width / 2f + i * width / posts;
                Box(root.transform, "Front Column", new Vector3(x, 7.2f, 8.8f),
                    new Vector3(0.38f, 14.4f, 0.38f), 0f, Flat(new Color(0.42f, 0.44f, 0.49f)));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Box(root.transform, "Stair Tower",
                    new Vector3(side * (width / 2f + 2.6f), 6.5f, 1f),
                    new Vector3(4.4f, 13f, 11f), 0f, Flat(new Color(0.62f, 0.64f, 0.69f)));
                Box(root.transform, "Tower Banner",
                    new Vector3(side * (width / 2f + 2.6f), 9.5f, 6.7f),
                    new Vector3(3.4f, 6.5f, 0.25f), 0f,
                    MaterialWithTexture(BillboardTexture(
                        side < 0 ? new Color(0.72f, 0.07f, 0.10f)
                                 : new Color(0.10f, 0.16f, 0.34f)), 1f, 1f));
            }
            // Roof edge truss line under the fascia.
            Box(root.transform, "Roof Truss", new Vector3(0f, 13.1f, 9.0f),
                new Vector3(width + 6f, 0.35f, 0.35f), 0f, Flat(new Color(0.30f, 0.32f, 0.37f)));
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
                Box(root.transform, "Flag Pole", new Vector3(x, 17.9f, -6f),
                    new Vector3(0.10f, 5.4f, 0.10f), 0f, Flat(Color.gray));
                Box(root.transform, "Flag", new Vector3(x + 1.6f, 19.6f, -6f),
                    new Vector3(3.2f, 1.9f, 0.06f), 0f,
                    Flat(flagColors[i % flagColors.Length]));
            }
        }

        private static void Fence(Transform parent, Vector3 from, Vector3 to)
        {
            float length = Vector3.Distance(from, to);
            Vector3 mid = (from + to) * 0.5f;
            float yaw = Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
            GameObject mesh = Box(parent, "Catch Fence",
                mid + Vector3.up * 2.6f, new Vector3(0.08f, 5.2f, length), yaw, null);
            Box(parent, "Fence Top Rail", mid + Vector3.up * 5.25f,
                new Vector3(0.16f, 0.16f, length), yaw, FencePostMaterial());
            Material mat = NewStandardMaterial("StandardTransparent");
            mat.mainTexture = FenceTexture();
            mat.mainTextureScale = new Vector2(length * 0.55f, 2.2f);
            mat.color = new Color(0.42f, 0.46f, 0.52f, 0.80f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_Mode", 3f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.renderQueue = 3000;
            mesh.GetComponent<MeshRenderer>().sharedMaterial = mat;

            int posts = Mathf.FloorToInt(length / 8f);
            for (int i = 0; i <= posts; i++)
            {
                Vector3 p = Vector3.Lerp(from, to, i / (float)Mathf.Max(1, posts));
                Box(parent, "Fence Post", p + Vector3.up * 2.6f,
                    new Vector3(0.22f, 5.2f, 0.22f), 0f, FencePostMaterial());
            }
        }

        private static void Billboard(Transform parent, Vector3 pos, float yaw, Color color)
        {
            GameObject root = new GameObject("Billboard");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Box(root.transform, "Board", new Vector3(0f, 2.4f, 0f),
                new Vector3(16f, 3.6f, 0.3f), 0f,
                MaterialWithTexture(BillboardTexture(color), 1f, 1f, 0.55f));
            Box(root.transform, "Board Frame", new Vector3(0f, 4.35f, 0f),
                new Vector3(16.4f, 0.28f, 0.42f), 0f, Flat(new Color(0.10f, 0.11f, 0.14f)));
            Box(root.transform, "Board Leg L", new Vector3(-6f, 0.6f, 0f),
                new Vector3(0.3f, 1.2f, 0.3f), 0f, Flat(Color.gray));
            Box(root.transform, "Board Leg R", new Vector3(6f, 0.6f, 0f),
                new Vector3(0.3f, 1.2f, 0.3f), 0f, Flat(Color.gray));
        }

        private static void TyreStack(Transform parent, Vector3 pos, bool red)
        {
            for (int i = 0; i < 3; i++)
            {
                GameObject tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tyre.name = "Tyre Wall";
                tyre.transform.SetParent(parent, false);
                tyre.transform.position = pos + Vector3.up * (0.35f + i * 0.62f);
                tyre.transform.localScale = new Vector3(0.95f, 0.3f, 0.95f);
                tyre.GetComponent<MeshRenderer>().sharedMaterial =
                    Flat(red ? new Color(0.72f, 0.12f, 0.13f)
                             : new Color(0.88f, 0.88f, 0.86f));
                Object.Destroy(tyre.GetComponent<Collider>());
            }
        }

        // Shared tree materials/meshes: one material per tone for the
        // whole circuit (not one per blob) keeps WebGL draw state and
        // material count down; the low-poly blob mesh is reused too.
        private static Material[] treeGreens;
        private static Material trunkMaterial;
        private static Material fencePostMaterial;
        private static Mesh[] canopyMeshes;

        private static Material FencePostMaterial()
        {
            if (fencePostMaterial == null)
            {
                fencePostMaterial = Flat(new Color(0.15f, 0.16f, 0.19f));
                fencePostMaterial.SetFloat("_Glossiness", 0.15f);
            }
            return fencePostMaterial;
        }

        // Deterministic 0..1 hash so tree shapes do not depend on the
        // global Random state at build time.
        private static float Hash01(float seed)
        {
            float v = Mathf.Sin(seed * 12.9898f) * 43758.5453f;
            return v - Mathf.Floor(v);
        }

        private static void EnsureTreeAssets()
        {
            if (treeGreens != null) return;
            // Dark, desaturated greens - no bright lime/cartoon tones.
            Color[] greens =
            {
                new Color(0.10f, 0.20f, 0.11f), new Color(0.13f, 0.24f, 0.12f),
                new Color(0.16f, 0.27f, 0.14f), new Color(0.09f, 0.18f, 0.12f),
                new Color(0.18f, 0.29f, 0.16f)
            };
            treeGreens = new Material[greens.Length];
            for (int i = 0; i < greens.Length; i++)
            {
                treeGreens[i] = Flat(greens[i]);
                treeGreens[i].SetFloat("_Glossiness", 0.04f);
                treeGreens[i].SetFloat("_Metallic", 0f);
            }
            trunkMaterial = Flat(new Color(0.22f, 0.17f, 0.12f));
            trunkMaterial.SetFloat("_Glossiness", 0.05f);
            trunkMaterial.SetFloat("_Metallic", 0f);
            canopyMeshes = new[] { BlobMesh(1.7f), BlobMesh(4.3f), BlobMesh(8.9f) };
        }

        // Irregular low-poly sphere (vertex-noise displaced) so canopies
        // have a broken, leafy silhouette instead of a smooth lollipop.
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
            EnsureTreeAssets();
            float seed = pos.x * 3.17f + pos.z * 5.71f;
            float trunkH = (3.1f + Hash01(seed + 1f) * 1.7f) * scale;
            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Tree Trunk";
            trunk.transform.SetParent(parent, false);
            trunk.transform.position = pos + Vector3.up * trunkH * 0.5f;
            trunk.transform.localScale =
                new Vector3(0.34f * scale, trunkH * 0.5f, 0.34f * scale);
            trunk.GetComponent<MeshRenderer>().sharedMaterial = trunkMaterial;
            Object.Destroy(trunk.GetComponent<Collider>());

            // 3-5 offset blobs clustered around the crown (not stacked
            // in a tower), varied size/height/tone per blob.
            int blobs = 3 + Mathf.FloorToInt(Hash01(seed + 2f) * 3f);
            float crownY = trunkH + 1.15f * scale;
            for (int i = 0; i < blobs; i++)
            {
                float h1 = Hash01(seed + 10f + i * 3.3f);
                float h2 = Hash01(seed + 20f + i * 4.1f);
                float h3 = Hash01(seed + 30f + i * 5.3f);
                float angle = h1 * Mathf.PI * 2f;
                float spread = i == 0 ? 0f : (1.1f + h2 * 1.5f) * scale;
                GameObject canopy = new GameObject("Tree Canopy");
                canopy.transform.SetParent(parent, false);
                canopy.transform.position = pos + new Vector3(
                    Mathf.Cos(angle) * spread,
                    crownY + (i == 0 ? 0.55f * scale
                                     : (h3 - 0.45f) * 1.9f * scale),
                    Mathf.Sin(angle) * spread);
                canopy.transform.localRotation = Quaternion.Euler(
                    h2 * 40f - 20f, h1 * 360f, h3 * 40f - 20f);
                float w = (i == 0 ? 4.6f : 2.7f + h2 * 1.9f) * scale;
                canopy.transform.localScale = new Vector3(
                    w, w * (0.66f + h3 * 0.22f), w * (0.82f + h1 * 0.36f));
                canopy.AddComponent<MeshFilter>().sharedMesh =
                    canopyMeshes[Mathf.FloorToInt(h3 * canopyMeshes.Length) %
                                 canopyMeshes.Length];
                MeshRenderer renderer = canopy.AddComponent<MeshRenderer>();
                renderer.sharedMaterial =
                    treeGreens[Mathf.FloorToInt(h1 * treeGreens.Length) %
                               treeGreens.Length];
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos,
            Vector3 size, float yaw, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = size;
            if (material != null)
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        // Clone a Resources template material so the Standard shader (and its
        // transparent/emission variants) is referenced by an asset and is not
        // stripped from player builds. Shader.Find alone renders magenta.
        public static Material NewStandardMaterial(string template = "StandardOpaque")
        {
            Material source = Resources.Load<Material>(template);
            if (source != null) return new Material(source);
            Shader shader = Shader.Find("Standard");
            return shader != null ? new Material(shader) : null;
        }

        public static Material Flat(Color color, string template = "StandardOpaque")
        {
            Material mat = NewStandardMaterial(template);
            mat.color = color;
            mat.SetFloat("_Glossiness", 0.35f);
            mat.SetFloat("_Metallic", 0.05f);
            return mat;
        }

        private static Material MaterialWithTexture(Texture2D texture,
            float scaleX, float scaleY, float glossiness = 0.25f)
        {
            Material mat = NewStandardMaterial();
            mat.mainTexture = texture;
            mat.mainTextureScale = new Vector2(scaleX, scaleY);
            mat.SetFloat("_Glossiness", glossiness);
            mat.SetFloat("_Metallic", 0.02f);
            return mat;
        }

        // ---- Procedural textures (no external assets needed) ----

        private static Texture2D MakeTexture(int size, System.Func<int, int, Color> pixel)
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

        private static Texture2D AsphaltTexture()
        {
            Random.InitState(7);
            const int s = 512;
            float[,] noise = new float[s, s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
                noise[x, y] = Random.value;
            return MakeTexture(s, (x, y) =>
            {
                float n = noise[x, y] * 0.6f +
                          noise[(x / 4) * 4 % s, (y / 4) * 4 % s] * 0.4f;
                float v = 0.13f + n * 0.11f;
                // Aggregate speckle.
                if (noise[(x + 97) % s, (y + 53) % s] > 0.93f) v += 0.10f;
                // Faint patch seams and hairline cracks.
                if (y % 256 < 2) v *= 0.8f;
                if (noise[(x + 31) % s, (y + 7) % s] > 0.985f) v *= 0.55f;
                // Polished darker wheel tracks either side of centre.
                float u = x / (float)s;
                float trackBand = Mathf.Exp(-Mathf.Pow((u - 0.36f) / 0.10f, 2f)) +
                                  Mathf.Exp(-Mathf.Pow((u - 0.64f) / 0.10f, 2f));
                v *= 1f - trackBand * 0.16f;
                return new Color(v, v, v + 0.018f);
            });
        }

        private static Texture2D RacingLineTexture()
        {
            Random.InitState(31);
            const int s = 512;
            return MakeTexture(s, (x, y) =>
            {
                float u = x / (float)s;
                float band = Mathf.Exp(-Mathf.Pow((u - 0.5f) / 0.30f, 2f));
                float streak = 0.85f + 0.15f * Mathf.Sin(y * 0.35f + x * 0.05f);
                float v = (0.20f - band * 0.075f) * streak +
                          Random.value * 0.025f;
                return new Color(v, v, v + 0.012f);
            });
        }

        private static Texture2D GrassTexture()
        {
            Random.InitState(11);
            const int s = 512;
            float[,] noise = new float[s, s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
                noise[x, y] = Random.value;
            return MakeTexture(s, (x, y) =>
            {
                // Mowing stripes plus noise variation.
                float stripe = (x / 64) % 2 == 0 ? 0.040f : 0f;
                float v = noise[x, y] * 0.09f + stripe;
                return new Color(0.24f + v * 0.7f, 0.36f + v, 0.15f + v * 0.5f);
            });
        }

        private static Texture2D RunoffTexture()
        {
            return MakeTexture(256, (x, y) =>
            {
                bool blue = ((x / 64) + (y / 64)) % 2 == 0;
                float v = ((x * 3 + y * 7) % 13) / 13f * 0.05f;
                return blue
                    ? new Color(0.13f + v, 0.42f + v, 0.62f + v)
                    : new Color(0.78f + v, 0.80f + v, 0.82f + v);
            });
        }

        private static Texture2D KerbTexture()
        {
            return MakeTexture(256, (x, y) =>
            {
                bool red = ((y + x / 2) / 64) % 2 == 0;
                float wear = ((x * 5 + y * 11) % 19) / 19f * 0.08f;
                return red
                    ? new Color(0.82f - wear, 0.07f, 0.08f)
                    : new Color(0.94f - wear, 0.94f - wear, 0.95f - wear);
            });
        }

        private static Texture2D CheckerTexture()
        {
            return MakeTexture(64, (x, y) =>
                ((x / 16) + (y / 16)) % 2 == 0 ? Color.black : Color.white);
        }

        private static Texture2D crowdTexture;

        private static Texture2D CrowdTexture()
        {
            if (crowdTexture != null) return crowdTexture;
            Random.InitState(23);
            const int s = 512;
            Color[,] dots = new Color[s / 4, s / 4];
            // Bright, high-contrast clothing with plenty of light/white
            // shirts so the banks read as a sunlit crowd from distance.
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

        private static Texture2D PitTexture()
        {
            const int s = 512;
            return MakeTexture(s, (x, y) =>
            {
                // Glass curtain wall with mullions and sky reflection.
                if (y > 236)
                {
                    if (x % 64 < 5 || y % 68 < 5)
                        return new Color(0.15f, 0.17f, 0.21f);
                    float refl = 0.5f + 0.5f * Mathf.Sin((x + y) * 0.022f);
                    float lit = ((x / 64) * 7 + (y / 68) * 3) % 5 == 0 ? 0.10f : 0f;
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
            // On pale/white boards the graphics must be dark ink, or the
            // white logo/text vanishes into the field.
            bool pale = baseColor.r * 0.3f + baseColor.g * 0.59f +
                        baseColor.b * 0.11f > 0.68f;
            Color ink = pale ? new Color(0.08f, 0.14f, 0.38f) : Color.white;
            Color subInk = pale ? new Color(0.82f, 0.07f, 0.10f) : light;
            Color logoField = pale ? new Color(0.82f, 0.07f, 0.10f) : Color.white;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = baseColor;
                float diag = (x - y * 0.8f) / w;
                if (diag > 0.72f) c = pale ? ink : dark;
                else if (diag > 0.66f) c = subInk;
                // Logo block.
                if (x > 36 && x < 132 && y > 68 && y < 188)
                {
                    c = logoField;
                    if (x > 56 && x < 112 && y > 96 && y < 160 &&
                        ((x - 56) / 18) % 2 == 0)
                        c = Color.white;
                }
                // Headline text bars.
                if (y > 88 && y < 132 && x > 164 && x < 456 && ((x - 164) / 26) % 2 == 0)
                    c = ink;
                if (y > 152 && y < 180 && x > 164 && x < 380 && ((x - 164) / 18) % 2 == 0)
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


        // Continuous low ad boards lining the circuit (red / white / navy
        // fictional sponsors), the strong horizontal lines of the reference.
        private static void BuildAdBoardLining(Transform parent, TrackData data)
        {
            // One bold graphic per board (no tiling), shared materials.
            Material[] mats =
            {
                MaterialWithTexture(BillboardTexture(new Color(0.82f, 0.06f, 0.09f)), 1f, 1f, 0.5f),
                MaterialWithTexture(BillboardTexture(new Color(0.96f, 0.96f, 0.94f)), 1f, 1f, 0.5f),
                MaterialWithTexture(BillboardTexture(new Color(0.07f, 0.12f, 0.34f)), 1f, 1f, 0.5f)
            };
            const float spacing = 22f;
            int count = Mathf.FloorToInt(data.Length / spacing);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos, tangent;
                data.Sample(i * spacing, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float yaw = Mathf.Atan2(tangent.x, tangent.z) * Mathf.Rad2Deg;
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    // Skip the pit-lane frontage so garage doors stay clear.
                    Vector3 bp = pos + side * (10.2f * sgn);
                    if (bp.z > 10f && bp.z < 22f && bp.x > -45f && bp.x < 95f)
                        continue;
                    // Near-continuous run (0.3 gap) both sides, taller
                    // than before, colour phase offset across the track.
                    Box(parent, "Ad Board", bp + Vector3.up * 0.68f,
                        new Vector3(0.35f, 1.36f, spacing - 0.3f), yaw,
                        mats[(i + (sgn > 0 ? 1 : 0)) % mats.Length]);
                }
            }
        }

        // Suzuka-style Ferris wheel landmark, slowly turning, cabins
        // upright. Placed east beyond Turn 1 so it sits in the left
        // background of the main-straight chase view (the old spot
        // beyond the esses was ~55 degrees off-axis behind the pit
        // building). Yaw turns the wheel face toward the straight.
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
            Material steel = Flat(new Color(0.94f, 0.95f, 0.98f), "StandardEmission");
            steel.EnableKeyword("_EMISSION");
            steel.SetColor("_EmissionColor", new Color(0.22f, 0.23f, 0.25f));
            Material steelDark = Flat(new Color(0.55f, 0.58f, 0.65f), "StandardEmission");
            steelDark.EnableKeyword("_EMISSION");
            steelDark.SetColor("_EmissionColor", new Color(0.10f, 0.11f, 0.12f));

            GameObject wheel = new GameObject("Wheel");
            wheel.transform.SetParent(root.transform, false);
            wheel.transform.localPosition = new Vector3(0f, hubHeight, 0f);

            // Rim segments + spokes.
            const int segments = 28;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                float a2 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 p1 = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
                Vector3 p2 = new Vector3(Mathf.Cos(a2) * radius, Mathf.Sin(a2) * radius, 0f);
                Beam(wheel.transform, p1, p2, 0.75f, steel);
                Beam(wheel.transform, Vector3.zero, p1, 0.30f, steelDark);
                // Inner rim ring for structure depth.
                Vector3 q1 = p1 * 0.82f;
                Vector3 q2 = p2 * 0.82f;
                Beam(wheel.transform, q1, q2, 0.38f, steelDark);
            }
            // Hub.
            GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hub.name = "Wheel Hub";
            hub.transform.SetParent(wheel.transform, false);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hub.transform.localScale = new Vector3(4.2f, 2.0f, 4.2f);
            hub.GetComponent<MeshRenderer>().sharedMaterial = steelDark;
            Object.Destroy(hub.GetComponent<Collider>());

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
                    Flat(new Color(0.45f, 0.62f, 0.78f)));
                Box(cabin.transform, "Cabin Hanger", new Vector3(0f, -0.5f, 0f),
                    new Vector3(0.35f, 1.5f, 0.35f), 0f, steelDark);
                cabinTransforms[i] = cabin.transform;
            }
            // Support legs + base.
            Beam(root.transform, new Vector3(-18f, 0f, 0f),
                new Vector3(0f, hubHeight, 0f), 1.4f, steel);
            Beam(root.transform, new Vector3(18f, 0f, 0f),
                new Vector3(0f, hubHeight, 0f), 1.4f, steel);
            Beam(root.transform, new Vector3(0f, 0f, -12f),
                new Vector3(0f, hubHeight, 0f), 1.0f, steelDark);
            Box(root.transform, "Wheel Base", new Vector3(0f, 1.2f, 0f),
                new Vector3(40f, 2.4f, 18f), 0f, Flat(new Color(0.74f, 0.73f, 0.70f)));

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
        // shared material/texture; 11 clouds x 2 quads is cheap and
        // reads billboard-soft from the straight and the esses alike.
        private static void BuildClouds(Transform parent)
        {
            Material mat = NewStandardMaterial("StandardTransparent");
            mat.mainTexture = CloudTexture();
            mat.color = new Color(1f, 1f, 1f, 0.92f);
            mat.SetFloat("_Glossiness", 0f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_Mode", 3f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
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
                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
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
                bool wire = (x % 8 < 1) || (y % 8 < 1) ||
                            ((x + y) % 16 < 1) || ((x - y + s) % 16 < 1);
                fenceTexture.SetPixel(x, y, wire
                    ? new Color(0.30f, 0.33f, 0.38f, 0.95f)
                    : new Color(0.30f, 0.33f, 0.38f, 0.03f));
            }
            fenceTexture.wrapMode = TextureWrapMode.Repeat;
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
