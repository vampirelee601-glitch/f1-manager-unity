using System.Collections.Generic;
using UnityEngine;

namespace F1ManagerPrototype
{
    /// <summary>
    /// Procedural 2026-spec F1 car. Bodywork is lofted through rounded
    /// cross-sections (nose, monocoque, sidepods, engine cover) instead of
    /// boxes, wings are extruded airfoil profiles, tyres are lathed with a
    /// sidewall bulge, and the halo is a tube along a curved path. The hero
    /// car gets extra detail; the other 21 share the same silhouette language
    /// at lower segment counts for iPhone WebGL performance.
    /// Root orientation: +Z forward, ground at y=0, length about 5.6 m.
    /// </summary>
    public static class CarFactory
    {
        private static readonly Dictionary<Color, Texture2D> LiveryCache =
            new Dictionary<Color, Texture2D>();
        private static Texture2D tyreTexture;
        private static Texture2D coverTexture;
        private static Texture2D carbonTexture;

        public static GameObject CreateCar(Color livery, bool detailed, out Transform[] wheels)
        {
            GameObject root = new GameObject(detailed ? "Hero F1 Car" : "F1 Car");
            int seg = detailed ? 16 : 10;
            Material paint = Paint(livery);
            Material accent = Paint(Color.Lerp(livery, Color.white, 0.5f));
            Material darkAccent = Paint(Color.Lerp(livery, Color.black, 0.45f));
            Material carbon = Carbon();
            Material black = TrackBuilder.Flat(new Color(0.04f, 0.04f, 0.05f));

            // ---- Floor with edge wing and diffuser strakes ----
            Loft(root.transform, "Floor", new[]
            {
                S(2.55f, 0.55f, 0.10f, 0.20f), S(1.6f, 0.92f, 0.08f, 0.18f),
                S(-0.4f, 0.98f, 0.08f, 0.18f), S(-2.2f, 0.92f, 0.10f, 0.22f),
                S(-2.72f, 0.70f, 0.22f, 0.42f)
            }, seg, carbon);
            if (detailed)
                for (int i = -2; i <= 2; i++)
                    Part(root.transform, "Diffuser Strake",
                        new Vector3(i * 0.22f, 0.30f, -2.66f),
                        new Vector3(0.025f, 0.34f, 0.42f), new Vector3(-16f, 0f, 0f), carbon);

            // ---- Monocoque: tapered, rounded shoulders ----
            Loft(root.transform, "Monocoque", new[]
            {
                S(1.55f, 0.20f, 0.30f, 0.62f), S(1.05f, 0.34f, 0.24f, 0.74f),
                S(0.35f, 0.44f, 0.20f, 0.82f), S(-0.45f, 0.46f, 0.20f, 0.86f),
                S(-1.15f, 0.40f, 0.22f, 0.92f)
            }, seg, paint);

            // ---- Nose: long, slim, drooping to the front wing ----
            Loft(root.transform, "Nose", new[]
            {
                S(2.86f, 0.075f, 0.20f, 0.34f), S(2.45f, 0.11f, 0.26f, 0.46f),
                S(1.95f, 0.15f, 0.32f, 0.58f), S(1.45f, 0.20f, 0.34f, 0.68f)
            }, seg, paint);
            // Nose stripe / number panel.
            Loft(root.transform, "Nose Stripe", new[]
            {
                S(2.70f, 0.045f, 0.30f, 0.375f), S(2.10f, 0.07f, 0.52f, 0.60f),
                S(1.55f, 0.09f, 0.62f, 0.70f)
            }, 8, accent);

            // ---- Sidepods: undercut, coke-bottle taper to the rear ----
            for (int side = -1; side <= 1; side += 2)
            {
                Loft(root.transform, side < 0 ? "Sidepod L" : "Sidepod R", new[]
                {
                    S(0.55f, 0.30f, 0.30f, 0.66f, side * 0.58f),
                    S(0.05f, 0.38f, 0.20f, 0.72f, side * 0.62f),
                    S(-0.85f, 0.36f, 0.18f, 0.70f, side * 0.60f),
                    S(-1.70f, 0.24f, 0.22f, 0.62f, side * 0.46f),
                    S(-2.35f, 0.13f, 0.30f, 0.54f, side * 0.30f)
                }, seg, paint);
                // Cooling inlet: dark rounded mouth on the front face.
                Loft(root.transform, "Inlet", new[]
                {
                    S(0.62f, 0.24f, 0.36f, 0.62f, side * 0.58f),
                    S(0.48f, 0.27f, 0.33f, 0.65f, side * 0.58f)
                }, 10, black);
                // Sidepod top louvre stripe.
                Part(root.transform, "Sidepod Stripe",
                    new Vector3(side * 0.66f, 0.70f, -0.55f),
                    new Vector3(0.30f, 0.035f, 1.15f), new Vector3(3f, 0f, side * -6f), accent);
                if (detailed)
                {
                    // Mirror on a stalk, bargeboard / floor fence.
                    Bar(root.transform, new Vector3(side * 0.42f, 0.80f, 0.38f),
                        new Vector3(side * 0.60f, 0.88f, 0.42f), 0.018f, carbon);
                    Loft(root.transform, "Mirror", new[]
                    {
                        S(0.50f, 0.11f, 0.83f, 0.95f, side * 0.64f),
                        S(0.38f, 0.11f, 0.83f, 0.95f, side * 0.64f)
                    }, 8, paint);
                    Part(root.transform, "Floor Fence",
                        new Vector3(side * 0.88f, 0.30f, 0.55f),
                        new Vector3(0.03f, 0.38f, 0.95f), new Vector3(0f, side * 14f, 0f), carbon);
                }
            }

            // ---- Engine cover, airbox, shark fin ----
            Loft(root.transform, "Engine Cover", new[]
            {
                S(-0.55f, 0.34f, 0.55f, 1.02f), S(-1.25f, 0.30f, 0.52f, 1.00f),
                S(-1.95f, 0.20f, 0.50f, 0.90f), S(-2.50f, 0.11f, 0.48f, 0.78f)
            }, seg, paint);
            Loft(root.transform, "Airbox", new[]
            {
                S(-0.28f, 0.16f, 0.92f, 1.24f), S(-0.62f, 0.20f, 0.90f, 1.28f),
                S(-1.00f, 0.15f, 0.88f, 1.18f)
            }, seg, darkAccent);
            Loft(root.transform, "Airbox Mouth", new[]
            {
                S(-0.22f, 0.12f, 0.98f, 1.20f), S(-0.34f, 0.13f, 0.97f, 1.21f)
            }, 10, black);
            // Thin fin from airbox to rear wing.
            ExtrudeZ(root.transform, "Shark Fin", new[]
            {
                new Vector2(-0.95f, 1.16f), new Vector2(-1.85f, 1.02f),
                new Vector2(-2.45f, 0.86f), new Vector2(-2.45f, 0.70f),
                new Vector2(-1.30f, 0.82f), new Vector2(-0.95f, 0.95f)
            }, 0.035f, accent);

            // ---- Cockpit opening, headrest, helmet ----
            Loft(root.transform, "Cockpit", new[]
            {
                S(0.72f, 0.26f, 0.66f, 0.84f), S(0.10f, 0.32f, 0.64f, 0.88f),
                S(-0.42f, 0.28f, 0.66f, 0.92f)
            }, seg, black);
            GameObject helmet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            helmet.name = "Driver Helmet";
            helmet.transform.SetParent(root.transform, false);
            helmet.transform.localPosition = new Vector3(0f, 0.90f, -0.02f);
            helmet.transform.localScale = new Vector3(0.40f, 0.44f, 0.46f);
            helmet.GetComponent<MeshRenderer>().sharedMaterial =
                Paint(detailed ? new Color(0.98f, 0.82f, 0.08f) : Color.white);
            Object.Destroy(helmet.GetComponent<Collider>());
            // Visor band wrapping the helmet front.
            Loft(root.transform, "Visor", new[]
            {
                S(0.24f, 0.17f, 0.90f, 1.02f), S(0.08f, 0.20f, 0.89f, 1.03f)
            }, 10, black);
            if (detailed)
            {
                Bar(root.transform, new Vector3(0.18f, 0.86f, 0.62f),
                    new Vector3(0.20f, 1.24f, 0.60f), 0.012f, carbon);
                Bar(root.transform, new Vector3(-0.18f, 0.86f, 0.62f),
                    new Vector3(-0.20f, 1.18f, 0.60f), 0.012f, carbon);
            }

            // ---- Halo: curved tube over the cockpit ----
            List<Vector3> halo = new List<Vector3>();
            halo.Add(new Vector3(0f, 0.80f, 0.78f));
            halo.Add(new Vector3(0f, 1.06f, 0.55f));
            halo.Add(new Vector3(0f, 1.14f, 0.22f));
            for (int i = 1; i <= 6; i++)
            {
                float t = i / 6f;
                float ang = t * Mathf.PI * 0.92f;
                halo.Add(new Vector3(-Mathf.Sin(ang) * 0.44f,
                    1.14f - t * 0.16f, 0.22f - (1f - Mathf.Cos(ang)) * 0.42f));
            }
            Tube(root.transform, "Halo L", halo, 0.045f, carbon, detailed ? 8 : 6);
            List<Vector3> haloR = new List<Vector3>();
            foreach (Vector3 pt in halo) haloR.Add(new Vector3(-pt.x, pt.y, pt.z));
            Tube(root.transform, "Halo R", haloR, 0.045f, carbon, detailed ? 8 : 6);

            // ---- Front wing: airfoil elements + endplates + cascade ----
            Wing(root.transform, "Front Wing Main", 2.92f, 0.10f, 0.62f, 2.02f, -4f, carbon);
            Wing(root.transform, "Front Wing Flap", 2.78f, 0.20f, 0.48f, 1.96f, -16f, paint);
            Wing(root.transform, "Front Wing Flap2", 2.66f, 0.30f, 0.34f, 1.78f, -26f, accent);
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(root.transform, "Front Endplate", new[]
                {
                    new Vector2(3.18f, 0.06f), new Vector2(3.18f, 0.30f),
                    new Vector2(2.86f, 0.44f), new Vector2(2.48f, 0.40f),
                    new Vector2(2.48f, 0.10f)
                }, 0.04f, paint, side * 1.0f);
                if (detailed)
                    Wing(root.transform, "Cascade", 2.86f, 0.38f, 0.30f, 0.34f, -20f,
                        carbon, side * 0.82f);
            }

            // ---- Rear wing: swan-neck pylon, main plane, flap, beam wing ----
            ExtrudeZ(root.transform, "Rear Pylon", new[]
            {
                new Vector2(-2.28f, 0.62f), new Vector2(-2.52f, 1.06f),
                new Vector2(-2.72f, 1.06f), new Vector2(-2.62f, 0.60f)
            }, 0.09f, carbon);
            Wing(root.transform, "Rear Wing Main", -2.66f, 1.02f, 0.42f, 1.06f, 14f, paint);
            Wing(root.transform, "Rear Wing Flap", -2.82f, 1.20f, 0.34f, 1.02f, 30f, darkAccent);
            Wing(root.transform, "Beam Wing", -2.72f, 0.62f, 0.30f, 0.92f, 18f, carbon);
            for (int side = -1; side <= 1; side += 2)
                ExtrudeZ(root.transform, "Rear Endplate", new[]
                {
                    new Vector2(-2.34f, 0.78f), new Vector2(-2.40f, 1.34f),
                    new Vector2(-2.98f, 1.38f), new Vector2(-3.02f, 0.82f)
                }, 0.04f, paint, side * 0.54f);
            // Exhaust.
            Bar(root.transform, new Vector3(0f, 0.66f, -2.52f),
                new Vector3(0f, 0.68f, -2.78f), 0.055f,
                TrackBuilder.Flat(new Color(0.35f, 0.33f, 0.36f)));

            // ---- Suspension: wishbones + pushrod, front and rear ----
            Suspension(root.transform, -0.84f, 1.74f, carbon, true);
            Suspension(root.transform, 0.84f, 1.74f, carbon, true);
            Suspension(root.transform, -0.84f, -1.80f, carbon, false);
            Suspension(root.transform, 0.84f, -1.80f, carbon, false);

            // ---- Wheels: lathed wide tyres, covers, colour ring ----
            List<Transform> wheelList = new List<Transform>();
            wheelList.Add(Wheel(root.transform, new Vector3(-0.87f, 0.37f, 1.74f), accent, detailed));
            wheelList.Add(Wheel(root.transform, new Vector3(0.87f, 0.37f, 1.74f), accent, detailed));
            wheelList.Add(Wheel(root.transform, new Vector3(-0.87f, 0.38f, -1.80f), accent, detailed));
            wheelList.Add(Wheel(root.transform, new Vector3(0.87f, 0.38f, -1.80f), accent, detailed));
            wheels = wheelList.ToArray();

            if (detailed)
            {
                GameObject lightGo = Part(root.transform, "Rain Light",
                    new Vector3(0f, 0.60f, -2.88f), new Vector3(0.13f, 0.24f, 0.05f),
                    Vector3.zero, null);
                Material rain = TrackBuilder.Flat(new Color(0.9f, 0.05f, 0.05f), "StandardEmission");
                rain.EnableKeyword("_EMISSION");
                rain.SetColor("_EmissionColor", new Color(1.4f, 0.05f, 0.05f));
                lightGo.GetComponent<MeshRenderer>().sharedMaterial = rain;
            }
            return root;
        }

        // ---------------- materials ----------------

        private static Material Paint(Color color)
        {
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = LiveryTexture(color);
            mat.color = Color.white;
            mat.SetFloat("_Metallic", 0.55f);
            mat.SetFloat("_Glossiness", 0.92f);
            mat.SetFloat("_GlossyReflections", 1f);
            return mat;
        }

        private static Material Carbon()
        {
            if (carbonTexture == null)
            {
                carbonTexture = new Texture2D(64, 64, TextureFormat.RGB24, true);
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float v = ((x / 4 + y / 4) % 2 == 0) ? 0.055f : 0.10f;
                    carbonTexture.SetPixel(x, y, new Color(v, v, v + 0.012f));
                }
                carbonTexture.wrapMode = TextureWrapMode.Repeat;
                carbonTexture.Apply();
            }
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = carbonTexture;
            mat.mainTextureScale = new Vector2(6f, 6f);
            mat.SetFloat("_Metallic", 0.35f);
            mat.SetFloat("_Glossiness", 0.65f);
            return mat;
        }

        // Livery paint texture: base colour, sweeping stripes, sponsor-like
        // bars and a number-ish panel. Original graphics, no real logos.
        private static Texture2D LiveryTexture(Color baseColor)
        {
            Texture2D cached;
            if (LiveryCache.TryGetValue(baseColor, out cached)) return cached;
            const int w = 256;
            const int h = 256;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            Color light = Color.Lerp(baseColor, Color.white, 0.55f);
            Color dark = Color.Lerp(baseColor, Color.black, 0.55f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = baseColor;
                float diag = (x + y * 0.6f) / w;
                if (diag > 0.62f && diag < 0.72f) c = light;
                else if (diag >= 0.72f && diag < 0.78f) c = dark;
                else if (y > h * 0.86f) c = dark;
                else if (y < h * 0.08f) c = light;
                // Sponsor-like bars.
                if (y > 96 && y < 112 && x > 30 && x < 150 && (x / 14) % 2 == 0)
                    c = Color.white;
                if (y > 122 && y < 132 && x > 30 && x < 110 && (x / 10) % 2 == 0)
                    c = dark;
                // Number-ish panel.
                if (x > 178 && x < 232 && y > 150 && y < 216)
                {
                    c = Color.white;
                    bool digit = (x > 192 && x < 204 && y > 162 && y < 204) ||
                                 (x > 210 && x < 222 && y > 162 && y < 204);
                    if (digit) c = new Color(0.05f, 0.05f, 0.08f);
                }
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply();
            LiveryCache[baseColor] = tex;
            return tex;
        }

        private static Texture2D TyreTexture()
        {
            if (tyreTexture != null) return tyreTexture;
            const int w = 256;
            const int h = 128;
            tyreTexture = new Texture2D(w, h, TextureFormat.RGB24, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = 0.035f + ((x * 7 + y * 13) % 17) / 17f * 0.03f;
                Color c = new Color(v, v, v + 0.006f);
                // Tread grooves.
                if (y > 34 && y < 94 && (x % 32) < 3) c = new Color(0.015f, 0.015f, 0.018f);
                // Pirelli-style colour ring + lettering blocks on sidewalls.
                if ((y > 14 && y < 22) || (y > h - 22 && y < h - 14))
                    c = new Color(0.92f, 0.75f, 0.05f);
                if ((y > 24 && y < 32) && (x % 42) < 22)
                    c = new Color(0.85f, 0.85f, 0.88f);
                tyreTexture.SetPixel(x, y, c);
            }
            tyreTexture.wrapMode = TextureWrapMode.Repeat;
            tyreTexture.Apply();
            return tyreTexture;
        }

        private static Texture2D CoverTexture()
        {
            if (coverTexture != null) return coverTexture;
            const int s = 128;
            coverTexture = new Texture2D(s, s, TextureFormat.RGB24, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x - s / 2f;
                float dy = y - s / 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (s / 2f);
                float ang = Mathf.Atan2(dy, dx);
                Color c = new Color(0.10f, 0.10f, 0.12f);
                if (r > 0.86f) c = new Color(0.55f, 0.57f, 0.62f);
                else if (r > 0.30f && Mathf.Abs(Mathf.Sin(ang * 5f)) < 0.28f)
                    c = new Color(0.30f, 0.32f, 0.36f);
                else if (r < 0.16f) c = new Color(0.75f, 0.08f, 0.08f);
                coverTexture.SetPixel(x, y, c);
            }
            coverTexture.Apply();
            return coverTexture;
        }

        // ---------------- geometry helpers ----------------

        private struct Section
        {
            public float Z;
            public float HalfWidth;
            public float YBottom;
            public float YTop;
            public float XOffset;
        }

        private static Section S(float z, float halfWidth, float yBottom, float yTop,
            float xOffset = 0f)
        {
            return new Section
            {
                Z = z, HalfWidth = halfWidth, YBottom = yBottom,
                YTop = yTop, XOffset = xOffset
            };
        }

        // Loft rounded (superellipse) cross-sections along Z.
        private static GameObject Loft(Transform parent, string name,
            Section[] sections, int radialSegments, Material material)
        {
            int rings = sections.Length;
            int seg = radialSegments;
            Vector3[] verts = new Vector3[rings * seg + 2];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            for (int i = 0; i < rings; i++)
            {
                Section s = sections[i];
                float cy = (s.YBottom + s.YTop) * 0.5f;
                float ry = (s.YTop - s.YBottom) * 0.5f;
                for (int j = 0; j < seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    float cos = Mathf.Cos(a);
                    float sin = Mathf.Sin(a);
                    // Superellipse exponent flattens top/bottom and sides.
                    float px = Mathf.Sign(cos) * Mathf.Pow(Mathf.Abs(cos), 0.72f);
                    float py = Mathf.Sign(sin) * Mathf.Pow(Mathf.Abs(sin), 0.80f);
                    verts[i * seg + j] = new Vector3(
                        s.XOffset + px * s.HalfWidth, cy + py * ry, s.Z);
                    uvs[i * seg + j] = new Vector2(j / (float)seg, i / (float)(rings - 1));
                }
            }
            for (int i = 0; i < rings - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * seg + j;
                int b = i * seg + (j + 1) % seg;
                int c = (i + 1) * seg + j;
                int d = (i + 1) * seg + (j + 1) % seg;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            // End caps (fans).
            int capA = rings * seg;
            int capB = rings * seg + 1;
            Section first = sections[0];
            Section last = sections[rings - 1];
            verts[capA] = new Vector3(first.XOffset,
                (first.YBottom + first.YTop) * 0.5f, first.Z);
            verts[capB] = new Vector3(last.XOffset,
                (last.YBottom + last.YTop) * 0.5f, last.Z);
            uvs[capA] = new Vector2(0.5f, 0f);
            uvs[capB] = new Vector2(0.5f, 1f);
            for (int j = 0; j < seg; j++)
            {
                tris.Add(capA); tris.Add(j); tris.Add((j + 1) % seg);
                int baseIdx = (rings - 1) * seg;
                tris.Add(capB); tris.Add(baseIdx + (j + 1) % seg); tris.Add(baseIdx + j);
            }

            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return MeshObject(parent, name, mesh, material);
        }

        // Extrude a ZY profile (x = z, y = height) across X thickness.
        private static GameObject ExtrudeZ(Transform parent, string name,
            Vector2[] profile, float thickness, Material material, float xCenter = 0f)
        {
            int n = profile.Length;
            Vector3[] verts = new Vector3[n * 2];
            Vector2[] uvs = new Vector2[n * 2];
            for (int i = 0; i < n; i++)
            {
                verts[i] = new Vector3(xCenter - thickness * 0.5f, profile[i].y, profile[i].x);
                verts[n + i] = new Vector3(xCenter + thickness * 0.5f, profile[i].y, profile[i].x);
                uvs[i] = new Vector2(profile[i].x * 0.2f, profile[i].y * 0.2f);
                uvs[n + i] = uvs[i];
            }
            List<int> tris = new List<int>();
            for (int i = 1; i < n - 1; i++)
            {
                tris.Add(0); tris.Add(i + 1); tris.Add(i);
                tris.Add(n); tris.Add(n + i); tris.Add(n + i + 1);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                tris.Add(i); tris.Add(j); tris.Add(n + j);
                tris.Add(i); tris.Add(n + j); tris.Add(n + i);
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return MeshObject(parent, name, mesh, material);
        }

        // Airfoil wing element extruded across its span.
        private static void Wing(Transform parent, string name, float zCenter,
            float y, float chord, float span, float pitchDeg, Material material,
            float xCenter = 0f)
        {
            Vector2[] profile = new Vector2[10];
            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f;
                float zz = zCenter + chord * (0.5f - t);
                float camber = Mathf.Sin(t * Mathf.PI) * chord * 0.10f;
                profile[i] = new Vector2(zz, y + camber + chord * 0.035f);
            }
            for (int i = 0; i < 5; i++)
            {
                float t = 1f - i / 4f;
                float zz = zCenter + chord * (0.5f - t);
                float camber = Mathf.Sin(t * Mathf.PI) * chord * 0.10f;
                profile[5 + i] = new Vector2(zz, y + camber - chord * 0.035f);
            }
            GameObject wing = ExtrudeZ(parent, name, profile, span, material, xCenter);
            wing.transform.RotateAround(new Vector3(xCenter, y, zCenter),
                Vector3.right, pitchDeg);
        }

        // Tube along a polyline path (halo).
        private static void Tube(Transform parent, string name, List<Vector3> path,
            float radius, Material material, int radialSegments)
        {
            int rings = path.Count;
            int seg = radialSegments;
            Vector3[] verts = new Vector3[rings * seg];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();
            for (int i = 0; i < rings; i++)
            {
                Vector3 tangent = i < rings - 1
                    ? (path[i + 1] - path[i]).normalized
                    : (path[i] - path[i - 1]).normalized;
                Vector3 side = Vector3.Cross(tangent, Vector3.up);
                if (side.sqrMagnitude < 0.001f) side = Vector3.right;
                side.Normalize();
                Vector3 up = Vector3.Cross(side, tangent).normalized;
                for (int j = 0; j < seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    verts[i * seg + j] = path[i] +
                        (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                    uvs[i * seg + j] = new Vector2(j / (float)seg, i * 0.2f);
                }
            }
            for (int i = 0; i < rings - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * seg + j;
                int b = i * seg + (j + 1) % seg;
                int c = (i + 1) * seg + j;
                int d = (i + 1) * seg + (j + 1) % seg;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            MeshObject(parent, name, mesh, material);
        }

        private static GameObject MeshObject(Transform parent, string name,
            Mesh mesh, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            // Double-sided: extruded profiles (wings/endplates/fin) must
            // read from both sides regardless of profile winding.
            if (material != null) material.SetFloat("_Cull", 0f);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go;
        }

        private static GameObject Part(Transform parent, string name, Vector3 pos,
            Vector3 size, Vector3 euler, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = size;
            if (material != null)
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static void Bar(Transform parent, Vector3 from, Vector3 to,
            float radius, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Bar";
            go.transform.SetParent(parent, false);
            Vector3 dir = to - from;
            go.transform.localPosition = (from + to) * 0.5f;
            go.transform.localRotation =
                Quaternion.FromToRotation(Vector3.up, dir.normalized);
            go.transform.localScale =
                new Vector3(radius * 2f, dir.magnitude * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
        }

        private static void Suspension(Transform parent, float x, float z,
            Material carbon, bool front)
        {
            float sign = Mathf.Sign(x);
            float inX = sign * 0.32f;
            // Upper and lower wishbones (two legs each) plus push/pull rod.
            Bar(parent, new Vector3(inX, 0.58f, z - 0.30f), new Vector3(x, 0.48f, z), 0.024f, carbon);
            Bar(parent, new Vector3(inX, 0.58f, z + 0.30f), new Vector3(x, 0.48f, z), 0.024f, carbon);
            Bar(parent, new Vector3(inX, 0.26f, z - 0.32f), new Vector3(x, 0.28f, z), 0.024f, carbon);
            Bar(parent, new Vector3(inX, 0.26f, z + 0.32f), new Vector3(x, 0.28f, z), 0.024f, carbon);
            Bar(parent, new Vector3(inX, front ? 0.72f : 0.34f, z + (front ? 0.18f : -0.18f)),
                new Vector3(x, 0.44f, z), 0.020f, carbon);
            // Brake duct.
            Loft(parent, "Brake Duct", new[]
            {
                S(z + 0.16f, 0.10f, 0.28f, 0.52f, x - sign * 0.10f),
                S(z - 0.16f, 0.10f, 0.28f, 0.52f, x - sign * 0.10f)
            }, 8, carbon);
        }

        private static Transform Wheel(Transform parent, Vector3 pos,
            Material accent, bool detailed)
        {
            GameObject pivot = new GameObject("Wheel Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pos;

            // Lathed tyre: radius profile across the width gives the
            // sidewall bulge and rounded shoulders of a real F1 tyre.
            int seg = detailed ? 28 : 18;
            float[] xs = { -0.21f, -0.20f, -0.16f, -0.08f, 0f, 0.08f, 0.16f, 0.20f, 0.21f };
            float[] rs = { 0.26f, 0.33f, 0.365f, 0.378f, 0.380f, 0.378f, 0.365f, 0.33f, 0.26f };
            Vector3[] verts = new Vector3[xs.Length * seg];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();
            for (int i = 0; i < xs.Length; i++)
            for (int j = 0; j < seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                verts[i * seg + j] = new Vector3(xs[i],
                    Mathf.Cos(a) * rs[i], Mathf.Sin(a) * rs[i]);
                uvs[i * seg + j] = new Vector2(j / (float)seg * 4f,
                    i / (float)(xs.Length - 1));
            }
            for (int i = 0; i < xs.Length - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * seg + j;
                int b = i * seg + (j + 1) % seg;
                int c = (i + 1) * seg + j;
                int d = (i + 1) * seg + (j + 1) % seg;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
            Mesh tyreMesh = new Mesh { name = "Tyre" };
            tyreMesh.vertices = verts;
            tyreMesh.uv = uvs;
            tyreMesh.triangles = tris.ToArray();
            tyreMesh.RecalculateNormals();
            tyreMesh.RecalculateBounds();
            Material tyreMat = TrackBuilder.NewStandardMaterial();
            tyreMat.mainTexture = TyreTexture();
            tyreMat.SetFloat("_Glossiness", 0.32f);
            tyreMat.SetFloat("_Metallic", 0.0f);
            MeshObject(pivot.transform, "Tyre", tyreMesh, tyreMat);

            // Wheel covers on both faces with spoke texture.
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cover.name = "Wheel Cover";
                cover.transform.SetParent(pivot.transform, false);
                cover.transform.localPosition = new Vector3(side * 0.195f, 0f, 0f);
                cover.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cover.transform.localScale = new Vector3(0.52f, 0.03f, 0.52f);
                Material coverMat = TrackBuilder.NewStandardMaterial();
                coverMat.mainTexture = CoverTexture();
                coverMat.SetFloat("_Metallic", 0.4f);
                coverMat.SetFloat("_Glossiness", 0.7f);
                cover.GetComponent<MeshRenderer>().sharedMaterial = coverMat;
                Object.Destroy(cover.GetComponent<Collider>());
            }

            // Accent marker so rotation reads at speed.
            Part(pivot.transform, "Tyre Marker", new Vector3(0f, 0.345f, 0f),
                new Vector3(0.44f, 0.07f, 0.12f), Vector3.zero, accent);
            return pivot.transform;
        }
    }
}
