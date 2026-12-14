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
        private static Texture2D carbonNormal;
        private static Texture2D glossTexture;
        private static Texture2D matteGlossTexture;
        private static readonly Dictionary<Color, Material> PaintCache =
            new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> MatteCache =
            new Dictionary<Color, Material>();
        private static Material wingGraphicMaterial;
        private static Material carbonMaterial;
        private static Material tyreMaterial;
        private static Material coverMaterial;

        public static GameObject CreateCar(Color livery, bool detailed, out Transform[] wheels)
        {
            GameObject root = new GameObject(detailed ? "Hero F1 Car" : "F1 Car");
            int seg = detailed ? 22 : 12;
            // Red Bull-reference colour blocking (from Eric's photos):
            // matte dark navy body, yellow nose tip/airbox, red engine
            // cover/fin/front-wing graphics. Fictional wordmark-like
            // graphics only, no real logos.
            bool rb = livery.b > livery.r * 2f && livery.r < 0.15f && livery.g < 0.18f;
            Material paint = rb ? PaintMatte(new Color(0.045f, 0.06f, 0.16f)) : Paint(livery);
            Material rbYellow = Paint(new Color(0.98f, 0.72f, 0.04f));
            Material rbRed = Paint(new Color(0.80f, 0.05f, 0.09f));
            Material accent = Paint(Color.Lerp(livery, Color.white, 0.5f));
            Material darkAccent = Paint(Color.Lerp(livery, Color.black, 0.45f));
            Material carbon = Carbon();
            Material black = TrackBuilder.Flat(new Color(0.04f, 0.04f, 0.05f));

            // ---- Floor with edge wing and diffuser strakes ----
            Loft(root.transform, "Floor", new[]
            {
                S(2.55f, 0.50f, 0.10f, 0.19f), S(1.6f, 0.86f, 0.08f, 0.17f),
                S(-0.4f, 0.94f, 0.08f, 0.17f), S(-2.2f, 0.86f, 0.10f, 0.21f),
                S(-2.72f, 0.64f, 0.22f, 0.40f)
            }, seg, carbon);
            // Diffuser: dark carbon ramp with visible vertical strakes.
            Part(root.transform, "Diffuser", new Vector3(0f, 0.25f, -2.68f),
                new Vector3(1.12f, 0.03f, 0.56f), new Vector3(-18f, 0f, 0f), carbon);
            int strakes = detailed ? 7 : 5;
            for (int i = 0; i < strakes; i++)
                Part(root.transform, "Diffuser Strake",
                    new Vector3((i - (strakes - 1) * 0.5f) * 0.17f, 0.28f, -2.70f),
                    new Vector3(0.018f, 0.30f, 0.50f), new Vector3(-18f, 0f, 0f), carbon);

            // Floor edge wing + vortex-generator fins (detailed car).
            for (int side = -1; side <= 1; side += 2)
            {
                Part(root.transform, "Floor Edge Wing",
                    new Vector3(side * 0.91f, 0.16f, -0.85f),
                    new Vector3(0.16f, 0.03f, 2.5f), new Vector3(0f, 0f, side * 7f), carbon);
                if (detailed)
                {
                    for (int i = 0; i < 4; i++)
                        Part(root.transform, "Floor Fin",
                            new Vector3(side * (0.80f + i * 0.05f), 0.24f, 0.95f - i * 0.22f),
                            new Vector3(0.025f, 0.20f, 0.42f),
                            new Vector3(0f, side * (10f + i * 4f), 0f), carbon);
                    // Bargeboard turning vane ahead of the sidepod.
                    ExtrudeZ(root.transform, "Bargeboard", new[]
                    {
                        new Vector2(1.28f, 0.14f), new Vector2(1.24f, 0.46f),
                        new Vector2(0.78f, 0.52f), new Vector2(0.62f, 0.16f)
                    }, 0.03f, carbon, side * 0.74f);
                }
            }

            // ---- Monocoque: tapered, rounded shoulders ----
            Loft(root.transform, "Monocoque", new[]
            {
                S(1.55f, 0.18f, 0.30f, 0.60f), S(1.05f, 0.31f, 0.24f, 0.72f),
                S(0.35f, 0.40f, 0.20f, 0.80f), S(-0.45f, 0.42f, 0.20f, 0.84f),
                S(-1.15f, 0.36f, 0.22f, 0.90f)
            }, seg, paint);

            // ---- Nose: long, slim, drooping to the front wing ----
            Loft(root.transform, "Nose", new[]
            {
                S(2.86f, 0.065f, 0.20f, 0.33f), S(2.45f, 0.095f, 0.26f, 0.44f),
                S(1.95f, 0.13f, 0.32f, 0.56f), S(1.45f, 0.18f, 0.34f, 0.66f)
            }, seg, paint);
            // Nose stripe / number panel.
            Loft(root.transform, "Nose Stripe", new[]
            {
                S(2.70f, 0.045f, 0.30f, 0.375f), S(2.10f, 0.07f, 0.52f, 0.60f),
                S(1.55f, 0.09f, 0.62f, 0.70f)
            }, 8, rb ? rbRed : accent);
            if (rb)
                Loft(root.transform, "Nose Tip Yellow", new[]
                {
                    S(2.88f, 0.078f, 0.195f, 0.345f), S(2.58f, 0.098f, 0.235f, 0.425f),
                    S(2.38f, 0.112f, 0.265f, 0.465f)
                }, seg, rbYellow);

            // ---- Sidepods: undercut, coke-bottle taper to the rear ----
            for (int side = -1; side <= 1; side += 2)
            {
                Loft(root.transform, side < 0 ? "Sidepod L" : "Sidepod R", new[]
                {
                    S(0.55f, 0.26f, 0.32f, 0.64f, side * 0.54f),
                    S(0.05f, 0.34f, 0.20f, 0.70f, side * 0.58f),
                    S(-0.85f, 0.31f, 0.20f, 0.68f, side * 0.55f),
                    S(-1.70f, 0.20f, 0.24f, 0.60f, side * 0.42f),
                    S(-2.35f, 0.11f, 0.32f, 0.52f, side * 0.27f)
                }, seg, paint);
                // Cooling inlet: dark rounded mouth on the front face.
                Loft(root.transform, "Inlet", new[]
                {
                    S(0.62f, 0.21f, 0.37f, 0.60f, side * 0.54f),
                    S(0.48f, 0.23f, 0.34f, 0.63f, side * 0.54f)
                }, 10, black);
                // Sidepod top louvre stripe.
                Part(root.transform, "Sidepod Stripe",
                    new Vector3(side * 0.60f, 0.68f, -0.55f),
                    new Vector3(0.26f, 0.03f, 1.15f), new Vector3(3f, 0f, side * -6f),
                    rb ? rbRed : accent);
                if (rb)
                    for (int i = 0; i < 6; i++)
                        Part(root.transform, "Sidepod Wordmark Bar",
                            new Vector3(side * 0.925f, 0.50f, 0.18f - i * 0.16f),
                            new Vector3(0.015f, 0.13f, 0.09f), Vector3.zero,
                            TrackBuilder.Flat(Color.white));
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
                    // Cooling louvres on the sidepod shoulder.
                    for (int i = 0; i < 5; i++)
                        Part(root.transform, "Louvre",
                            new Vector3(side * 0.63f, 0.64f - i * 0.012f, -0.15f - i * 0.17f),
                            new Vector3(0.28f, 0.02f, 0.09f),
                            new Vector3(-14f, 0f, side * -8f), black);
                    // Mirror glass face.
                    Part(root.transform, "Mirror Glass",
                        new Vector3(side * 0.64f, 0.89f, 0.375f),
                        new Vector3(0.19f, 0.10f, 0.015f), Vector3.zero,
                        TrackBuilder.Flat(new Color(0.65f, 0.78f, 0.92f)));
                }
            }

            // ---- Engine cover, airbox, shark fin ----
            Loft(root.transform, "Engine Cover", new[]
            {
                S(-0.55f, 0.27f, 0.58f, 0.98f), S(-1.25f, 0.24f, 0.55f, 0.96f),
                S(-1.95f, 0.16f, 0.52f, 0.87f), S(-2.50f, 0.09f, 0.50f, 0.76f)
            }, seg, paint);
            Loft(root.transform, "Airbox", new[]
            {
                S(-0.28f, 0.13f, 0.90f, 1.16f), S(-0.62f, 0.16f, 0.88f, 1.19f),
                S(-1.00f, 0.12f, 0.86f, 1.10f)
            }, seg, rb ? rbYellow : darkAccent);
            Loft(root.transform, "Airbox Mouth", new[]
            {
                S(-0.22f, 0.095f, 0.95f, 1.13f), S(-0.34f, 0.105f, 0.94f, 1.14f)
            }, 10, black);
            // Thin fin from airbox to rear wing.
            ExtrudeZ(root.transform, "Shark Fin", new[]
            {
                new Vector2(-0.95f, 1.08f), new Vector2(-1.85f, 0.97f),
                new Vector2(-2.45f, 0.84f), new Vector2(-2.45f, 0.68f),
                new Vector2(-1.30f, 0.80f), new Vector2(-0.95f, 0.92f)
            }, 0.028f, rb ? rbRed : accent);
            if (rb)
                Loft(root.transform, "Engine Cover Red", new[]
                {
                    S(-0.60f, 0.24f, 0.78f, 1.00f), S(-1.30f, 0.20f, 0.76f, 0.98f),
                    S(-2.00f, 0.13f, 0.70f, 0.89f), S(-2.48f, 0.08f, 0.62f, 0.78f)
                }, seg, rbRed);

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
                Paint(rb ? Color.white :
                    detailed ? new Color(0.98f, 0.82f, 0.08f) : Color.white);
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

            if (detailed)
            {
                // Headrest pads either side of the helmet.
                for (int side = -1; side <= 1; side += 2)
                    Loft(root.transform, "Headrest", new[]
                    {
                        S(0.18f, 0.09f, 0.78f, 0.98f, side * 0.27f),
                        S(-0.30f, 0.09f, 0.78f, 1.00f, side * 0.27f)
                    }, 8, darkAccent);
                // Steering wheel: rim tube + spokes + display.
                List<Vector3> rim = new List<Vector3>();
                for (int i = 0; i <= 14; i++)
                {
                    float a = i / 14f * Mathf.PI * 2f;
                    rim.Add(new Vector3(Mathf.Cos(a) * 0.17f,
                        0.86f + Mathf.Sin(a) * 0.13f, 0.34f));
                }
                Tube(root.transform, "Steering Rim", rim, 0.022f, carbon, 6);
                Part(root.transform, "Wheel Display", new Vector3(0f, 0.88f, 0.33f),
                    new Vector3(0.16f, 0.09f, 0.03f), Vector3.zero,
                    TrackBuilder.Flat(new Color(0.05f, 0.35f, 0.45f), "StandardEmission"));
                // Helmet centre stripe.
                Loft(root.transform, "Helmet Stripe", new[]
                {
                    S(0.20f, 0.055f, 1.06f, 1.14f), S(-0.05f, 0.065f, 1.09f, 1.16f),
                    S(-0.26f, 0.05f, 1.02f, 1.10f)
                }, 8, rb ? rbRed : accent);
                // Pitot tube on the nose.
                Bar(root.transform, new Vector3(0f, 0.62f, 1.72f),
                    new Vector3(0f, 0.78f, 1.86f), 0.012f, carbon);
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
            Wing(root.transform, "Front Wing Main", 2.92f, 0.09f, 0.66f, 2.08f, -4f,
                rb ? WingGraphic() : carbon);
            Wing(root.transform, "Front Wing Flap", 2.78f, 0.20f, 0.48f, 2.00f, -16f,
                rb ? carbon : paint);
            Wing(root.transform, "Front Wing Flap2", 2.66f, 0.30f, 0.34f, 1.82f, -26f,
                rb ? rbRed : accent);
            if (detailed)
                Wing(root.transform, "Front Wing Flap3", 2.56f, 0.40f, 0.26f, 1.52f, -34f, carbon);
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(root.transform, "Front Endplate", new[]
                {
                    new Vector2(3.18f, 0.06f), new Vector2(3.18f, 0.30f),
                    new Vector2(2.86f, 0.44f), new Vector2(2.48f, 0.40f),
                    new Vector2(2.48f, 0.10f)
                }, 0.025f, carbon, side * 1.0f);
                if (detailed)
                {
                    Wing(root.transform, "Cascade", 2.86f, 0.38f, 0.30f, 0.34f, -20f,
                        carbon, side * 0.82f);
                    Part(root.transform, "Endplate Foot",
                        new Vector3(side * 1.0f, 0.07f, 2.86f),
                        new Vector3(0.20f, 0.03f, 0.72f), new Vector3(0f, side * -6f, 0f), carbon);
                }
            }

            // ---- Rear wing: swan-neck pylon, main plane, flap, beam wing ----
            ExtrudeZ(root.transform, "Rear Pylon", new[]
            {
                new Vector2(-2.28f, 0.62f), new Vector2(-2.52f, 1.06f),
                new Vector2(-2.72f, 1.06f), new Vector2(-2.62f, 0.60f)
            }, 0.06f, carbon);
            // Carbon main plane/flap (not painted slabs) with a thin
            // livery trailing edge; RB keeps red edge + white wordmark bars.
            Wing(root.transform, "Rear Wing Main", -2.62f, 1.00f, 0.38f, 1.02f, 12f, carbon);
            Wing(root.transform, "Rear Wing Flap", -2.78f, 1.16f, 0.30f, 0.94f, 28f, carbon);
            Material wingEdge = rb ? rbRed : accent;
            Part(root.transform, "Rear Wing Main Edge", new Vector3(0f, 0.96f, -2.82f),
                new Vector3(1.02f, 0.018f, 0.05f), new Vector3(12f, 0f, 0f), wingEdge);
            Part(root.transform, "Rear Wing Flap Edge", new Vector3(0f, 1.09f, -2.93f),
                new Vector3(0.94f, 0.018f, 0.045f), new Vector3(28f, 0f, 0f), wingEdge);
            Wing(root.transform, "Beam Wing", -2.70f, 0.60f, 0.26f, 0.84f, 16f, carbon);
            if (detailed)
                Wing(root.transform, "Beam Wing Upper", -2.80f, 0.72f, 0.20f, 0.76f, 22f, carbon);
            if (rb)
                for (int i = 0; i < 7; i++)
                    Part(root.transform, "Rear Wing Wordmark Bar",
                        new Vector3(-0.36f + i * 0.12f, 1.20f, -2.95f),
                        new Vector3(0.07f, 0.11f, 0.015f), new Vector3(28f, 0f, 0f),
                        TrackBuilder.Flat(Color.white));
            for (int side = -1; side <= 1; side += 2)
            {
                // Small, thin carbon endplate + small livery accent stripe.
                ExtrudeZ(root.transform, "Rear Endplate", new[]
                {
                    new Vector2(-2.42f, 0.88f), new Vector2(-2.46f, 1.30f),
                    new Vector2(-2.94f, 1.33f), new Vector2(-2.97f, 0.90f)
                }, 0.022f, carbon, side * 0.50f);
                Part(root.transform, "Endplate Stripe",
                    new Vector3(side * 0.515f, 1.24f, -2.70f),
                    new Vector3(0.012f, 0.045f, 0.42f), new Vector3(-4f, 0f, 0f), wingEdge);
            }
            if (detailed)
                for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 3; i++)
                    Part(root.transform, "Endplate Louvre",
                        new Vector3(side * 0.515f, 1.14f - i * 0.09f, -2.74f),
                        new Vector3(0.012f, 0.025f, 0.28f),
                        new Vector3(18f, 0f, 0f), black);
            // Exhaust.
            Bar(root.transform, new Vector3(0f, 0.66f, -2.52f),
                new Vector3(0f, 0.68f, -2.78f), 0.055f,
                TrackBuilder.Flat(new Color(0.42f, 0.34f, 0.30f)));
            if (detailed)
                for (int side = -1; side <= 1; side += 2)
                    Bar(root.transform, new Vector3(side * 0.11f, 0.62f, -2.54f),
                        new Vector3(side * 0.12f, 0.64f, -2.76f), 0.026f,
                        TrackBuilder.Flat(new Color(0.38f, 0.32f, 0.30f)));

            // ---- Suspension: wishbones + pushrod, front and rear ----
            Suspension(root.transform, -0.84f, 1.74f, carbon, true, detailed);
            Suspension(root.transform, 0.84f, 1.74f, carbon, true, detailed);
            Suspension(root.transform, -0.84f, -1.80f, carbon, false, detailed);
            Suspension(root.transform, 0.84f, -1.80f, carbon, false, detailed);

            // ---- Wheels: lathed wide tyres, covers, colour ring ----
            List<Transform> wheelList = new List<Transform>();
            wheelList.Add(Wheel(root.transform, new Vector3(-0.88f, 0.37f, 1.74f), accent, detailed, 0.23f));
            wheelList.Add(Wheel(root.transform, new Vector3(0.88f, 0.37f, 1.74f), accent, detailed, 0.23f));
            wheelList.Add(Wheel(root.transform, new Vector3(-0.88f, 0.38f, -1.80f), accent, detailed, 0.26f));
            wheelList.Add(Wheel(root.transform, new Vector3(0.88f, 0.38f, -1.80f), accent, detailed, 0.26f));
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
            Material cached;
            if (PaintCache.TryGetValue(color, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = LiveryTexture(color);
            mat.color = Color.white;
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(false));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.38f);
            mat.SetFloat("_Glossiness", 0.84f);
            mat.SetFloat("_EnvMapIntensity", 0.85f);
            mat.SetFloat("_GlossyReflections", 1f);
            PaintCache[color] = mat;
            return mat;
        }

        // Matte paint (Red Bull-style navy) vs glossy carbon contrast.
        private static Material PaintMatte(Color color)
        {
            Material cached;
            if (MatteCache.TryGetValue(color, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = LiveryTexture(color);
            mat.color = Color.white;
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(true));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.18f);
            mat.SetFloat("_Glossiness", 0.50f);
            mat.SetFloat("_EnvMapIntensity", 0.45f);
            MatteCache[color] = mat;
            return mat;
        }

        // Metallic(R)/smoothness(A) noise map: breaks the uniform plastic
        // highlight into panel-to-panel roughness variation. Effective
        // smoothness = _Glossiness * alpha (paint ~0.66-0.84, matte ~0.35-0.50).
        private static Texture2D RoughnessTexture(bool matte)
        {
            if (matte && matteGlossTexture != null) return matteGlossTexture;
            if (!matte && glossTexture != null) return glossTexture;
            const int s = 256;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float low = 0.5f + 0.5f * Mathf.Sin(x * 0.045f + Mathf.Sin(y * 0.03f) * 2.2f)
                    * Mathf.Sin(y * 0.038f + 1.3f);
                float grain = ((x * 31 + y * 57) % 23) / 23f;
                float n = low * 0.75f + grain * 0.25f;
                float alpha = matte ? 0.70f + n * 0.30f : 0.78f + n * 0.22f;
                tex.SetPixel(x, y, new Color(0.82f + n * 0.18f, 0f, 0f, alpha));
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply();
            if (matte) matteGlossTexture = tex; else glossTexture = tex;
            return tex;
        }

        // Front-wing graphic: carbon base, big red lettering-like sweep.
        private static Material WingGraphic()
        {
            if (wingGraphicMaterial != null) return wingGraphicMaterial;
            const int w = 512;
            const int h = 256;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = new Color(0.035f, 0.035f, 0.045f);
                float sweep = (x + y * 1.6f) / (float)w;
                bool letter = sweep > 0.18f && sweep < 0.92f &&
                    ((x / 34) % 2 == 0) && y > 42 && y < h - 42 &&
                    ((y / 26) % 3 != 0);
                if (letter) c = new Color(0.82f, 0.04f, 0.08f);
                if (y < 14 || y > h - 14) c = new Color(0.55f, 0.03f, 0.06f);
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = tex;
            mat.SetFloat("_Metallic", 0.40f);
            mat.SetFloat("_Glossiness", 0.82f);
            wingGraphicMaterial = mat;
            return mat;
        }

        private static Material Carbon()
        {
            if (carbonMaterial != null) return carbonMaterial;
            if (carbonTexture == null)
            {
                // 2x2 twill weave: alternating horizontal/vertical tows
                // with a highlight ridge, plus a matching normal map so
                // light rakes across the weave like real carbon fibre.
                const int s = 128;
                carbonTexture = new Texture2D(s, s, TextureFormat.RGB24, true);
                carbonNormal = new Texture2D(s, s, TextureFormat.RGB24, true);
                for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    int towX = x / 8;
                    int towY = y / 8;
                    bool horizontal = (towX + towY) % 2 == 0;
                    float phase = horizontal ? (y % 8) / 8f : (x % 8) / 8f;
                    float ridge = Mathf.Sin(phase * Mathf.PI);
                    float v = 0.016f + ridge * 0.045f;
                    carbonTexture.SetPixel(x, y, new Color(v, v, v + 0.010f));
                    float slope = Mathf.Cos(phase * Mathf.PI) * 0.55f;
                    Vector3 n = horizontal
                        ? new Vector3(0f, slope, 1f).normalized
                        : new Vector3(slope, 0f, 1f).normalized;
                    carbonNormal.SetPixel(x, y,
                        new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f));
                }
                carbonTexture.wrapMode = TextureWrapMode.Repeat;
                carbonTexture.anisoLevel = 4;
                carbonTexture.Apply();
                carbonNormal.wrapMode = TextureWrapMode.Repeat;
                carbonNormal.Apply();
            }
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = carbonTexture;
            mat.mainTextureScale = new Vector2(10f, 10f);
            mat.SetTexture("_BumpMap", carbonNormal);
            mat.SetFloat("_BumpScale", 0.6f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_Metallic", 0.35f);
            mat.SetFloat("_Glossiness", 0.72f);
            carbonMaterial = mat;
            return mat;
        }

        // Livery paint texture: base colour, sweeping stripes, sponsor-like
        // bars and a number-ish panel. Original graphics, no real logos.
        private static Texture2D LiveryTexture(Color baseColor)
        {
            Texture2D cached;
            if (LiveryCache.TryGetValue(baseColor, out cached)) return cached;
            const int w = 512;
            const int h = 512;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            Color light = Color.Lerp(baseColor, Color.white, 0.55f);
            Color dark = Color.Lerp(baseColor, Color.black, 0.55f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = baseColor;
                float diag = (x + y * 0.6f) / w;
                // Subtle vertical shading so panels read as curved paint,
                // not flat colour blocks.
                float shade = 0.92f + 0.08f * Mathf.Sin(y / (float)h * Mathf.PI);
                float grain = (((x * 31 + y * 57) % 19) / 19f - 0.5f) * 0.05f;
                c = baseColor * (shade + grain);
                if (diag > 0.62f && diag < 0.70f) c = light;
                else if (diag >= 0.70f && diag < 0.725f) c = Color.white;
                else if (diag >= 0.725f && diag < 0.78f) c = dark;
                else if (y > h * 0.88f) c = dark;
                else if (y > h * 0.865f) c = light;
                else if (y < h * 0.07f) c = light;
                // Sponsor-like bars.
                if (y > 192 && y < 224 && x > 60 && x < 300 && (x / 28) % 2 == 0)
                    c = Color.white;
                if (y > 244 && y < 264 && x > 60 && x < 220 && (x / 20) % 2 == 0)
                    c = dark;
                if (y > 280 && y < 294 && x > 60 && x < 170 && (x / 16) % 2 == 0)
                    c = light;
                // Number panel with two segmented digits.
                if (x > 356 && x < 464 && y > 300 && y < 432)
                {
                    c = Color.white;
                    bool digit = (x > 384 && x < 408 && y > 324 && y < 408) ||
                                 (x > 420 && x < 444 && y > 324 && y < 408);
                    bool counter = (x > 392 && x < 400 && y > 348 && y < 384) ||
                                   (x > 428 && x < 436 && y > 348 && y < 384);
                    if (digit && !counter) c = new Color(0.05f, 0.05f, 0.08f);
                }
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            LiveryCache[baseColor] = tex;
            return tex;
        }

        private static Texture2D TyreTexture()
        {
            if (tyreTexture != null) return tyreTexture;
            const int w = 512;
            const int h = 256;
            tyreTexture = new Texture2D(w, h, TextureFormat.RGB24, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = 0.030f + ((x * 7 + y * 13) % 17) / 17f * 0.028f;
                Color c = new Color(v, v, v + 0.006f);
                // Worn tread band with fine grooves and pick-up speckle.
                if (y > 78 && y < 178)
                {
                    c = new Color(v + 0.018f, v + 0.018f, v + 0.022f);
                    if ((x % 24) < 3) c = new Color(0.014f, 0.014f, 0.017f);
                    if (((x * 31 + y * 17) % 61) == 0)
                        c = new Color(0.10f, 0.10f, 0.11f);
                }
                // Compound colour rings + raised lettering blocks.
                if ((y > 30 && y < 37) || (y > h - 37 && y < h - 30))
                    c = new Color(0.52f, 0.42f, 0.07f);
                if ((y > 44 && y < 54) && (x % 96) < 40 && ((x % 96) / 8) % 2 == 0)
                    c = new Color(0.55f, 0.44f, 0.09f);
                if ((y > h - 54 && y < h - 44) && (x % 96) < 40 && ((x % 96) / 8) % 2 == 0)
                    c = new Color(0.48f, 0.10f, 0.10f);
                tyreTexture.SetPixel(x, y, c);
            }
            tyreTexture.wrapMode = TextureWrapMode.Repeat;
            tyreTexture.anisoLevel = 8;
            tyreTexture.Apply();
            return tyreTexture;
        }

        private static Texture2D CoverTexture()
        {
            if (coverTexture != null) return coverTexture;
            const int s = 256;
            coverTexture = new Texture2D(s, s, TextureFormat.RGB24, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x - s / 2f;
                float dy = y - s / 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy) / (s / 2f);
                float ang = Mathf.Atan2(dy, dx);
                Color c = new Color(0.045f, 0.045f, 0.055f);
                if (r > 0.96f) c = new Color(0.42f, 0.07f, 0.08f);
                else if (r > 0.92f) c = new Color(0.48f, 0.38f, 0.08f);
                else if (r > 0.86f) c = new Color(0.08f, 0.08f, 0.10f);
                else if (r > 0.34f && Mathf.Abs(Mathf.Sin(ang * 5f)) < 0.30f)
                    c = new Color(0.16f, 0.17f, 0.20f);
                else if (r > 0.20f && r < 0.30f && Mathf.Abs(Mathf.Sin(ang * 10f)) < 0.35f)
                    c = new Color(0.26f, 0.27f, 0.30f);
                else if (r < 0.11f) c = new Color(0.40f, 0.06f, 0.06f);
                else if (r < 0.20f) c = new Color(0.20f, 0.21f, 0.24f);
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
            Material carbon, bool front, bool detailed)
        {
            float sign = Mathf.Sign(x);
            float inX = sign * 0.32f;
            // Upper and lower wishbones plus push/pull rod. Non-hero cars
            // use single legs per level to save draw calls on iPhone.
            if (detailed)
            {
                Bar(parent, new Vector3(inX, 0.58f, z - 0.30f), new Vector3(x, 0.48f, z), 0.024f, carbon);
                Bar(parent, new Vector3(inX, 0.58f, z + 0.30f), new Vector3(x, 0.48f, z), 0.024f, carbon);
                Bar(parent, new Vector3(inX, 0.26f, z - 0.32f), new Vector3(x, 0.28f, z), 0.024f, carbon);
                Bar(parent, new Vector3(inX, 0.26f, z + 0.32f), new Vector3(x, 0.28f, z), 0.024f, carbon);
            }
            else
            {
                Bar(parent, new Vector3(inX, 0.58f, z), new Vector3(x, 0.48f, z), 0.030f, carbon);
                Bar(parent, new Vector3(inX, 0.26f, z), new Vector3(x, 0.28f, z), 0.030f, carbon);
            }
            Bar(parent, new Vector3(inX, front ? 0.72f : 0.34f, z + (front ? 0.18f : -0.18f)),
                new Vector3(x, 0.44f, z), 0.020f, carbon);
            if (!detailed) return;
            // Track rod to the steering arm.
            Bar(parent, new Vector3(inX, 0.40f, z + (front ? -0.34f : 0.34f)),
                new Vector3(x, 0.40f, z), 0.018f, carbon);
            // Brake duct.
            Loft(parent, "Brake Duct", new[]
            {
                S(z + 0.16f, 0.10f, 0.28f, 0.52f, x - sign * 0.10f),
                S(z - 0.16f, 0.10f, 0.28f, 0.52f, x - sign * 0.10f)
            }, 8, carbon);
        }

        private static Transform Wheel(Transform parent, Vector3 pos,
            Material accent, bool detailed, float halfWidth = 0.21f)
        {
            GameObject pivot = new GameObject("Wheel Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pos;

            // Lathed tyre: radius profile across the width gives the
            // sidewall bulge and rounded shoulders of a real F1 tyre.
            int seg = detailed ? 36 : 20;
            float hw = halfWidth;
            float[] xs = { -hw, -hw * 0.95f, -hw * 0.76f, -hw * 0.38f, 0f,
                hw * 0.38f, hw * 0.76f, hw * 0.95f, hw };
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
            if (tyreMaterial == null)
            {
                tyreMaterial = TrackBuilder.NewStandardMaterial();
                tyreMaterial.mainTexture = TyreTexture();
                tyreMaterial.SetFloat("_Glossiness", 0.38f);
                tyreMaterial.SetFloat("_Metallic", 0.0f);
            }
            MeshObject(pivot.transform, "Tyre", tyreMesh, tyreMaterial);

            // Wheel covers with spoke texture (outer face only on
            // non-hero cars to save draw calls).
            int outer = pos.x >= 0f ? 1 : -1;
            for (int side = -1; side <= 1; side += 2)
            {
                if (!detailed && side != outer) continue;
                GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cover.name = "Wheel Cover";
                cover.transform.SetParent(pivot.transform, false);
                cover.transform.localPosition = new Vector3(side * (hw - 0.015f), 0f, 0f);
                cover.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cover.transform.localScale = new Vector3(0.52f, 0.03f, 0.52f);
                if (coverMaterial == null)
                {
                    coverMaterial = TrackBuilder.NewStandardMaterial();
                    coverMaterial.mainTexture = CoverTexture();
                    coverMaterial.SetFloat("_Metallic", 0.30f);
                    coverMaterial.SetFloat("_Glossiness", 0.55f);
                }
                cover.GetComponent<MeshRenderer>().sharedMaterial = coverMaterial;
                Object.Destroy(cover.GetComponent<Collider>());
            }

            // Accent marker so rotation reads at speed (hero car).
            if (detailed)
                Part(pivot.transform, "Tyre Marker", new Vector3(0f, 0.345f, 0f),
                    new Vector3(0.40f, 0.05f, 0.09f), Vector3.zero, accent);
            return pivot.transform;
        }
    }
}
