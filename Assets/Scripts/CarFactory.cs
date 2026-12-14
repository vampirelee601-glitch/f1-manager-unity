using System.Collections.Generic;
using UnityEngine;

namespace F1ManagerPrototype
{
    /// <summary>
    /// Procedural 2026-spec F1 car, built for iPhone WebGL.
    ///
    /// Bodywork is lofted through asymmetric superellipse cross-sections
    /// (undercut sidepods, teardrop engine cover, slim drooping nose) and
    /// the section list is Catmull-Rom subdivided before meshing, so the
    /// surfaces curve continuously instead of kinking at every section.
    /// Seam vertices are duplicated for clean UVs and their normals welded
    /// afterwards; end caps get their own vertices so cap shading never
    /// bleeds into the flanks. Wings are real airfoil profiles swept along
    /// span stations with tip taper / rise / sweep. Tyres are lathed with
    /// a sidewall bulge, rolled shoulders and a flat crown.
    ///
    /// Every car (hero + 21 AI) gets suspension wishbones, brake ducts,
    /// mirrors, halo, helmet/visor, floor edge + fins, cascades, diffuser
    /// strakes, exhaust + wastegates, rain light and livery decals. That
    /// is affordable because all static parts are merged per material
    /// (and each wheel's parts likewise) before returning, so a car is
    /// roughly two dozen draw calls instead of a hundred.
    ///
    /// Root orientation: +Z forward, ground at y=0. Footprint is fixed
    /// (RaceManager separation depends on it): front wing span 2.08 m,
    /// nothing ahead of z=3.18, nothing behind z=-2.97, tyre radius
    /// 0.37 m front / 0.38 m rear with the contact patch exactly on y=0.
    /// </summary>
    public static class CarFactory
    {
        // Shared, cached materials/textures: 22 cars must not allocate
        // 22 copies of anything.
        private static readonly Dictionary<string, Material> PaintCache =
            new Dictionary<string, Material>();
        private static readonly Dictionary<string, Texture2D> LiveryCache =
            new Dictionary<string, Texture2D>();
        private static readonly Dictionary<Color, Material> WordmarkCache =
            new Dictionary<Color, Material>();
        private static Texture2D flakeTexture;
        private static Texture2D glossTexture;
        private static Texture2D matteGlossTexture;
        private static Texture2D carbonTexture;
        private static Texture2D carbonNormal;
        private static Texture2D tyreTexture;
        private static Texture2D coverTexture;
        private static Texture2D wordmarkTexture;
        private static Texture2D numberTexture;
        private static Texture2D blobTexture;
        private static Material wingGraphicMaterial;
        private static Material carbonMaterial;
        private static Material tyreMaterial;
        private static Material coverMaterial;
        private static Material numberMaterial;
        private static Material rainMaterial;
        private static Material blobMaterial;

        public static GameObject CreateCar(Color livery, bool detailed, out Transform[] wheels)
        {
            GameObject root = new GameObject(detailed ? "Hero F1 Car" : "F1 Car");
            int seg = detailed ? 26 : 16;
            int wingStations = detailed ? 13 : 9;

            // Red Bull-reference colour blocking (from Eric's photos):
            // matte dark navy body, yellow nose tip/airbox/mirrors, red
            // engine-cover spine/fin/front-wing graphics. Fictional
            // wordmark-like graphics only, no real logos.
            bool rb = livery.b > livery.r * 2f && livery.r < 0.15f && livery.g < 0.18f;
            Color accentColor = Color.Lerp(livery, Color.white, 0.35f);
            Material paint = rb
                ? PaintMatte(new Color(0.045f, 0.06f, 0.16f), new Color(0.80f, 0.05f, 0.09f))
                : Paint(livery, accentColor);
            Material rbYellow = PaintSolid(new Color(0.98f, 0.72f, 0.04f));
            Material rbRed = PaintSolid(new Color(0.80f, 0.05f, 0.09f));
            Material accent = PaintSolid(accentColor);
            Material darkAccent = PaintSolid(Color.Lerp(livery, Color.black, 0.45f));
            Material carbon = Carbon();
            Material black = TrackBuilder.FlatGloss(new Color(0.030f, 0.030f, 0.038f), 0.28f, 0.0f);
            Material visor = TrackBuilder.FlatGloss(new Color(0.020f, 0.035f, 0.070f), 0.95f, 0.25f);
            Material mirrorGlass = TrackBuilder.FlatGloss(new Color(0.55f, 0.68f, 0.85f), 0.95f, 0.6f);
            Material exhaustMetal = TrackBuilder.FlatGloss(new Color(0.40f, 0.32f, 0.27f), 0.42f, 0.85f);
            float lum = livery.r * 0.3f + livery.g * 0.59f + livery.b * 0.11f;
            Material wordmark = WordmarkMat(lum < 0.45f ? Color.white : new Color(0.05f, 0.05f, 0.07f));
            Transform body = root.transform;

            // Contact grounding: soft blob shadow (real shadow map still
            // draws on top). Excluded from the static merge by name.
            BlobShadow(body);

            // ---- Floor, edge wing, diffuser ----
            Loft(body, "Floor", new[]
            {
                S(2.55f, 0.46f, 0.090f, 0.160f, expX: 0.55f, expY: 0.55f),
                S(1.90f, 0.72f, 0.070f, 0.140f, expX: 0.55f, expY: 0.55f),
                S(1.00f, 0.88f, 0.065f, 0.130f, expX: 0.55f, expY: 0.55f),
                S(0.00f, 0.94f, 0.065f, 0.130f, expX: 0.55f, expY: 0.55f),
                S(-1.20f, 0.94f, 0.070f, 0.140f, expX: 0.55f, expY: 0.55f),
                S(-2.00f, 0.88f, 0.090f, 0.170f, expX: 0.58f, expY: 0.58f),
                S(-2.45f, 0.74f, 0.160f, 0.300f, expX: 0.62f, expY: 0.62f),
                S(-2.72f, 0.60f, 0.260f, 0.420f, expX: 0.65f, expY: 0.65f)
            }, seg, carbon);
            // Diffuser ramp + vertical strakes + side fences.
            Part(body, "Diffuser", new Vector3(0f, 0.24f, -2.64f),
                new Vector3(1.10f, 0.028f, 0.52f), new Vector3(-17f, 0f, 0f), carbon);
            int strakes = detailed ? 7 : 5;
            for (int i = 0; i < strakes; i++)
                Part(body, "Diffuser Strake",
                    new Vector3((i - (strakes - 1) * 0.5f) * 0.165f, 0.26f, -2.66f),
                    new Vector3(0.016f, 0.28f, 0.48f), new Vector3(-17f, 0f, 0f), carbon);
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(body, "Diffuser Fence", new[]
                {
                    new Vector2(-2.38f, 0.10f), new Vector2(-2.90f, 0.14f),
                    new Vector2(-2.90f, 0.42f), new Vector2(-2.44f, 0.30f)
                }, 0.022f, carbon, side * 0.56f);
                // Floor edge wing with an upturned rear curl.
                Part(body, "Floor Edge Wing",
                    new Vector3(side * 0.92f, 0.145f, -0.80f),
                    new Vector3(0.17f, 0.026f, 2.45f), new Vector3(0f, side * 2f, side * 8f), carbon);
                Part(body, "Floor Edge Curl",
                    new Vector3(side * 0.93f, 0.19f, -1.95f),
                    new Vector3(0.15f, 0.024f, 0.55f), new Vector3(-10f, 0f, side * 22f), carbon);
                // Vortex-generator fins ahead of the sidepod.
                int fins = detailed ? 5 : 3;
                for (int i = 0; i < fins; i++)
                    Part(body, "Floor Fin",
                        new Vector3(side * (0.78f + i * 0.045f), 0.22f, 1.02f - i * 0.20f),
                        new Vector3(0.022f, 0.19f, 0.40f),
                        new Vector3(0f, side * (10f + i * 4f), 0f), carbon);
                // Bargeboard turning vane + floor fence.
                ExtrudeZ(body, "Bargeboard", new[]
                {
                    new Vector2(1.30f, 0.13f), new Vector2(1.26f, 0.44f),
                    new Vector2(0.96f, 0.52f), new Vector2(0.70f, 0.50f),
                    new Vector2(0.60f, 0.15f)
                }, 0.026f, carbon, side * 0.72f);
                Part(body, "Floor Fence",
                    new Vector3(side * 0.87f, 0.28f, 0.52f),
                    new Vector3(0.026f, 0.36f, 0.92f), new Vector3(0f, side * 14f, 0f), carbon);
            }

            // ---- Monocoque: low, wide shoulders, pinched top ----
            Loft(body, "Monocoque", new[]
            {
                S(1.62f, 0.160f, 0.32f, 0.58f, topPinch: 0.82f, bottomPinch: 0.90f),
                S(1.15f, 0.270f, 0.26f, 0.66f, topPinch: 0.82f, bottomPinch: 0.90f),
                S(0.55f, 0.360f, 0.22f, 0.72f, topPinch: 0.84f, bottomPinch: 0.90f),
                S(0.00f, 0.400f, 0.20f, 0.76f, topPinch: 0.84f, bottomPinch: 0.90f),
                S(-0.50f, 0.420f, 0.20f, 0.80f, topPinch: 0.84f, bottomPinch: 0.90f),
                S(-1.05f, 0.370f, 0.22f, 0.86f, topPinch: 0.82f, bottomPinch: 0.90f)
            }, seg, paint);

            // ---- Nose: slim, drooping, teardrop section ----
            Loft(body, "Nose", new[]
            {
                S(2.90f, 0.055f, 0.220f, 0.320f, topPinch: 0.78f, bottomPinch: 0.92f),
                S(2.55f, 0.075f, 0.270f, 0.400f, topPinch: 0.78f, bottomPinch: 0.92f),
                S(2.15f, 0.095f, 0.330f, 0.490f, topPinch: 0.80f, bottomPinch: 0.92f),
                S(1.75f, 0.120f, 0.360f, 0.560f, topPinch: 0.80f, bottomPinch: 0.92f),
                S(1.40f, 0.160f, 0.340f, 0.630f, topPinch: 0.82f, bottomPinch: 0.92f)
            }, seg, paint);
            if (rb)
                Loft(body, "Nose Tip Yellow", new[]
                {
                    S(2.92f, 0.062f, 0.212f, 0.328f, topPinch: 0.78f),
                    S(2.60f, 0.082f, 0.258f, 0.408f, topPinch: 0.78f),
                    S(2.40f, 0.092f, 0.288f, 0.448f, topPinch: 0.80f)
                }, seg, rbYellow);
            // Centre stripe hugging the nose top + number panel decal.
            Loft(body, "Nose Stripe", new[]
            {
                S(2.66f, 0.030f, 0.345f, 0.392f),
                S(2.15f, 0.042f, 0.452f, 0.498f),
                S(1.62f, 0.055f, 0.548f, 0.600f)
            }, 10, rb ? rbRed : accent);
            Decal(body, "Nose Number", new Vector3(0f, 0.500f, 2.16f),
                new Vector2(0.14f, 0.19f), new Vector3(-77f, 0f, 0f), NumberMat());
            // Nose-to-wing mounting pylons + pitot + camera pods.
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(body, "Nose Pylon", new[]
                {
                    new Vector2(3.00f, 0.09f), new Vector2(2.88f, 0.23f),
                    new Vector2(2.72f, 0.29f), new Vector2(2.78f, 0.11f)
                }, 0.024f, carbon, side * 0.07f);
                Part(body, "Nose Camera", new Vector3(side * 0.155f, 0.565f, 1.30f),
                    new Vector3(0.07f, 0.045f, 0.13f), new Vector3(0f, side * 8f, 0f), black);
            }
            Bar(body, new Vector3(0f, 0.60f, 1.68f), new Vector3(0f, 0.76f, 1.82f), 0.011f, carbon);

            // ---- Sidepods: undercut, downwash top, coke-bottle rear ----
            for (int side = -1; side <= 1; side += 2)
            {
                Loft(body, side < 0 ? "Sidepod L" : "Sidepod R", new[]
                {
                    S(0.72f, 0.240f, 0.34f, 0.66f, side * 0.52f, topPinch: 0.88f, bottomPinch: 0.70f),
                    S(0.35f, 0.330f, 0.24f, 0.70f, side * 0.57f, topPinch: 0.88f, bottomPinch: 0.70f),
                    S(-0.25f, 0.350f, 0.20f, 0.68f, side * 0.58f, topPinch: 0.88f, bottomPinch: 0.70f),
                    S(-0.95f, 0.320f, 0.20f, 0.62f, side * 0.54f, topPinch: 0.88f, bottomPinch: 0.72f),
                    S(-1.55f, 0.240f, 0.23f, 0.55f, side * 0.45f, topPinch: 0.88f, bottomPinch: 0.75f),
                    S(-2.05f, 0.150f, 0.28f, 0.50f, side * 0.34f, topPinch: 0.88f, bottomPinch: 0.78f),
                    S(-2.40f, 0.090f, 0.34f, 0.47f, side * 0.25f, topPinch: 0.88f, bottomPinch: 0.80f)
                }, seg, paint);
                // Cooling inlet: recessed dark mouth, brow splitter, vane.
                Loft(body, "Inlet", new[]
                {
                    S(0.80f, 0.205f, 0.395f, 0.625f, side * 0.52f, topPinch: 0.9f, bottomPinch: 0.85f),
                    S(0.58f, 0.225f, 0.365f, 0.645f, side * 0.53f, topPinch: 0.9f, bottomPinch: 0.85f)
                }, 12, black);
                Part(body, "Inlet Brow", new Vector3(side * 0.52f, 0.655f, 0.72f),
                    new Vector3(0.46f, 0.028f, 0.20f), new Vector3(-6f, 0f, 0f), carbon);
                Part(body, "Inlet Vane", new Vector3(side * 0.52f, 0.51f, 0.78f),
                    new Vector3(0.022f, 0.22f, 0.10f), Vector3.zero, carbon);
                // Shoulder stripe following the downwash slope.
                Part(body, "Sidepod Stripe", new Vector3(side * 0.58f, 0.672f, -0.45f),
                    new Vector3(0.20f, 0.024f, 1.45f), new Vector3(-4f, 0f, side * -7f),
                    rb ? rbRed : accent);
                // Wordmark decal on the flank (one quad, all liveries).
                SideDecal(body, "Sidepod Wordmark", side, 0.465f, 0.175f,
                    new[] { 0.28f, -0.28f, -0.84f },
                    new[] { 0.915f, 0.940f, 0.885f }, wordmark);
                // Cooling louvres on the shoulder.
                int louvres = detailed ? 5 : 3;
                for (int i = 0; i < louvres; i++)
                    Part(body, "Louvre",
                        new Vector3(side * 0.615f, 0.648f - i * 0.014f, -0.05f - i * 0.18f),
                        new Vector3(0.27f, 0.018f, 0.09f),
                        new Vector3(-14f, 0f, side * -8f), black);
                // Mirror on a stalk, glass face aft.
                Bar(body, new Vector3(side * 0.40f, 0.73f, 0.36f),
                    new Vector3(side * 0.58f, 0.82f, 0.40f), 0.016f, carbon);
                Loft(body, "Mirror", new[]
                {
                    S(0.48f, 0.105f, 0.785f, 0.905f, side * 0.635f, topPinch: 0.85f),
                    S(0.35f, 0.105f, 0.785f, 0.905f, side * 0.635f, topPinch: 0.85f)
                }, 10, rb ? rbYellow : accent);
                Part(body, "Mirror Glass", new Vector3(side * 0.635f, 0.845f, 0.345f),
                    new Vector3(0.18f, 0.10f, 0.014f), Vector3.zero, mirrorGlass);
            }

            // ---- Engine cover (teardrop), airbox, shark fin ----
            Loft(body, "Engine Cover", new[]
            {
                S(-0.45f, 0.260f, 0.55f, 0.94f, topPinch: 0.55f, bottomPinch: 0.95f),
                S(-1.00f, 0.235f, 0.52f, 0.93f, topPinch: 0.55f, bottomPinch: 0.95f),
                S(-1.60f, 0.180f, 0.50f, 0.87f, topPinch: 0.58f, bottomPinch: 0.95f),
                S(-2.15f, 0.125f, 0.48f, 0.79f, topPinch: 0.60f, bottomPinch: 0.95f),
                S(-2.52f, 0.080f, 0.47f, 0.70f, topPinch: 0.62f, bottomPinch: 0.95f)
            }, seg, paint);
            // Coloured spine over the cover (red on the RB reference).
            Loft(body, "Engine Spine", new[]
            {
                S(-0.55f, 0.195f, 0.70f, 0.955f, topPinch: 0.60f),
                S(-1.20f, 0.165f, 0.68f, 0.940f, topPinch: 0.60f),
                S(-1.90f, 0.115f, 0.62f, 0.865f, topPinch: 0.62f),
                S(-2.48f, 0.070f, 0.55f, 0.715f, topPinch: 0.62f)
            }, seg, rb ? rbRed : accent);
            Loft(body, "Airbox", new[]
            {
                S(-0.18f, 0.115f, 0.86f, 1.13f, topPinch: 0.75f),
                S(-0.48f, 0.150f, 0.84f, 1.17f, topPinch: 0.75f),
                S(-0.85f, 0.130f, 0.82f, 1.11f, topPinch: 0.75f),
                S(-1.15f, 0.090f, 0.80f, 1.02f, topPinch: 0.75f)
            }, seg, rb ? rbYellow : darkAccent);
            Loft(body, "Airbox Mouth", new[]
            {
                S(-0.14f, 0.085f, 0.92f, 1.10f, topPinch: 0.8f),
                S(-0.26f, 0.095f, 0.91f, 1.11f, topPinch: 0.8f)
            }, 12, black);
            Part(body, "Airbox Splitter", new Vector3(0f, 1.01f, -0.15f),
                new Vector3(0.018f, 0.17f, 0.12f), Vector3.zero, carbon);
            // T-cam on top, camera pods flanking the airbox.
            Part(body, "T-Cam", new Vector3(0f, 1.195f, -0.48f),
                new Vector3(0.17f, 0.035f, 0.08f), Vector3.zero, rb ? rbYellow : accent);
            Bar(body, new Vector3(0f, 1.15f, -0.48f), new Vector3(0f, 1.19f, -0.48f), 0.014f, carbon);
            for (int side = -1; side <= 1; side += 2)
                Part(body, "Airbox Camera", new Vector3(side * 0.20f, 1.02f, -0.42f),
                    new Vector3(0.09f, 0.05f, 0.14f), new Vector3(0f, side * 10f, 0f), black);
            ExtrudeZ(body, "Shark Fin", new[]
            {
                new Vector2(-0.92f, 1.06f), new Vector2(-1.45f, 1.00f),
                new Vector2(-2.00f, 0.92f), new Vector2(-2.44f, 0.82f),
                new Vector2(-2.44f, 0.66f), new Vector2(-1.55f, 0.76f),
                new Vector2(-0.98f, 0.88f)
            }, 0.024f, rb ? rbRed : accent);

            // ---- Cockpit, headrest, helmet, visor ----
            Loft(body, "Cockpit", new[]
            {
                S(0.78f, 0.240f, 0.62f, 0.78f, topPinch: 0.85f),
                S(0.20f, 0.300f, 0.60f, 0.82f, topPinch: 0.85f),
                S(-0.35f, 0.270f, 0.62f, 0.86f, topPinch: 0.85f)
            }, seg, black);
            for (int side = -1; side <= 1; side += 2)
                Loft(body, "Headrest", new[]
                {
                    S(0.14f, 0.085f, 0.74f, 0.94f, side * 0.265f),
                    S(-0.32f, 0.085f, 0.74f, 0.96f, side * 0.265f)
                }, 10, darkAccent);
            GameObject helmet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            helmet.name = "Driver Helmet";
            helmet.transform.SetParent(body, false);
            helmet.transform.localPosition = new Vector3(0f, 0.84f, -0.04f);
            helmet.transform.localScale = new Vector3(0.37f, 0.41f, 0.43f);
            helmet.GetComponent<MeshRenderer>().sharedMaterial =
                PaintSolid(rb ? Color.white : new Color(0.98f, 0.82f, 0.08f));
            Object.Destroy(helmet.GetComponent<Collider>());
            Loft(body, "Visor", new[]
            {
                S(0.17f, 0.150f, 0.855f, 0.965f, topPinch: 0.9f),
                S(0.03f, 0.182f, 0.845f, 0.975f, topPinch: 0.9f)
            }, 12, visor);
            Part(body, "Visor Strip", new Vector3(0f, 0.985f, 0.10f),
                new Vector3(0.26f, 0.035f, 0.10f), new Vector3(-18f, 0f, 0f),
                rb ? rbRed : accent);
            Loft(body, "Helmet Stripe", new[]
            {
                S(0.10f, 0.045f, 0.965f, 1.002f),
                S(-0.04f, 0.055f, 1.015f, 1.052f),
                S(-0.20f, 0.040f, 0.945f, 0.982f)
            }, 8, rb ? rbRed : accent);
            // Antennae either side of the cockpit.
            Bar(body, new Vector3(0.17f, 0.80f, 0.58f), new Vector3(0.19f, 1.14f, 0.56f), 0.010f, carbon);
            Bar(body, new Vector3(-0.17f, 0.80f, 0.58f), new Vector3(-0.19f, 1.08f, 0.56f), 0.010f, carbon);
            if (detailed)
            {
                // Steering rim + display + harness straps (hero only:
                // barely visible on AI cars).
                List<Vector3> rim = new List<Vector3>();
                for (int i = 0; i < 16; i++)
                {
                    float a = i / 16f * Mathf.PI * 2f;
                    rim.Add(new Vector3(Mathf.Cos(a) * 0.165f,
                        0.815f + Mathf.Sin(a) * 0.125f, 0.32f));
                }
                Tube(body, "Steering Rim", rim, 0.021f, carbon, 6, true);
                Part(body, "Wheel Display", new Vector3(0f, 0.83f, 0.31f),
                    new Vector3(0.15f, 0.085f, 0.028f), Vector3.zero,
                    TrackBuilder.Flat(new Color(0.05f, 0.35f, 0.45f), "StandardEmission"));
                for (int side = -1; side <= 1; side += 2)
                    Part(body, "Harness", new Vector3(side * 0.11f, 0.80f, 0.02f),
                        new Vector3(0.07f, 0.02f, 0.42f), new Vector3(12f, 0f, 0f),
                        TrackBuilder.FlatGloss(new Color(0.45f, 0.05f, 0.08f), 0.5f, 0.0f));
            }

            // ---- Halo: front leg + two side arcs into the chassis ----
            Material haloMat = rb ? paint : carbon;
            Tube(body, "Halo Front", new List<Vector3>
            {
                new Vector3(0f, 0.74f, 0.76f), new Vector3(0f, 0.94f, 0.58f),
                new Vector3(0f, 1.05f, 0.32f), new Vector3(0f, 1.065f, 0.20f)
            }, 0.042f, haloMat, detailed ? 10 : 8);
            for (int side = -1; side <= 1; side += 2)
                Tube(body, side < 0 ? "Halo L" : "Halo R", new List<Vector3>
                {
                    new Vector3(0f, 1.065f, 0.20f),
                    new Vector3(side * 0.20f, 1.065f, 0.14f),
                    new Vector3(side * 0.38f, 1.04f, -0.02f),
                    new Vector3(side * 0.45f, 1.00f, -0.20f),
                    new Vector3(side * 0.43f, 0.92f, -0.40f),
                    new Vector3(side * 0.31f, 0.74f, -0.52f)
                }, 0.042f, haloMat, detailed ? 10 : 8);

            // ---- Front wing: stacked airfoil elements, tips rising ----
            // Pitch sign: positive = leading edge down, trailing edge up.
            Wing(body, "Front Wing Main", 2.88f, 0.085f, 0.56f, 2.08f, 6f,
                rb ? WingGraphic() : carbon, 0f, 0.055f, 0.82f, 0.10f, wingStations, rb);
            Wing(body, "Front Wing Flap", 2.72f, 0.165f, 0.44f, 2.00f, 16f,
                carbon, 0f, 0.06f, 0.80f, 0.10f, wingStations);
            Wing(body, "Front Wing Flap2", 2.60f, 0.26f, 0.36f, 1.86f, 24f,
                rb ? rbRed : accent, 0f, 0.055f, 0.78f, 0.09f, wingStations);
            Wing(body, "Front Wing Flap3", 2.50f, 0.35f, 0.28f, 1.58f, 32f,
                carbon, 0f, 0.04f, 0.80f, 0.07f, wingStations);
            if (detailed)
                Wing(body, "Front Wing Flap4", 2.42f, 0.43f, 0.22f, 1.30f, 38f,
                    carbon, 0f, 0.03f, 0.82f, 0.05f, wingStations);
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(body, "Front Endplate", new[]
                {
                    new Vector2(3.18f, 0.055f), new Vector2(3.18f, 0.24f),
                    new Vector2(3.02f, 0.34f), new Vector2(2.72f, 0.42f),
                    new Vector2(2.44f, 0.42f), new Vector2(2.44f, 0.10f),
                    new Vector2(2.80f, 0.055f)
                }, 0.024f, carbon, side * 1.005f);
                Part(body, "Endplate Stripe", new Vector3(side * 1.02f, 0.30f, 2.78f),
                    new Vector3(0.012f, 0.05f, 0.52f), new Vector3(-8f, 0f, 0f),
                    rb ? rbRed : accent);
                Part(body, "Endplate Foot", new Vector3(side * 1.0f, 0.052f, 2.82f),
                    new Vector3(0.19f, 0.024f, 0.68f), new Vector3(0f, side * -5f, 0f), carbon);
                Wing(body, "Cascade", 2.80f, 0.36f, 0.27f, 0.34f, 22f,
                    carbon, side * 0.80f, 0.02f, 0.85f, 0.03f, 5);
                if (detailed)
                    for (int i = 0; i < 2; i++)
                        Part(body, "Endplate Louvre",
                            new Vector3(side * 1.02f, 0.20f - i * 0.07f, 2.62f),
                            new Vector3(0.012f, 0.022f, 0.30f),
                            new Vector3(16f, 0f, 0f), black);
            }

            // ---- Rear wing, beam wing, exhaust, rain light ----
            ExtrudeZ(body, "Rear Pylon", new[]
            {
                new Vector2(-2.28f, 0.56f), new Vector2(-2.46f, 0.92f),
                new Vector2(-2.64f, 0.94f), new Vector2(-2.58f, 0.54f)
            }, 0.055f, carbon);
            Wing(body, "Rear Wing Main", -2.60f, 0.92f, 0.40f, 1.06f, 14f,
                carbon, 0f, 0.01f, 0.94f, 0.02f, wingStations);
            Wing(body, "Rear Wing Flap", -2.74f, 1.06f, 0.30f, 0.98f, 30f,
                carbon, 0f, 0.01f, 0.94f, 0.02f, wingStations);
            Part(body, "Gurney Flap", new Vector3(0f, 1.145f, -2.875f),
                new Vector3(0.96f, 0.035f, 0.014f), new Vector3(30f, 0f, 0f),
                rb ? rbRed : accent);
            Part(body, "DRS Pod", new Vector3(0f, 0.99f, -2.68f),
                new Vector3(0.09f, 0.07f, 0.24f), new Vector3(18f, 0f, 0f), carbon);
            // Wordmark across the flap's upper surface.
            Decal(body, "Rear Wing Wordmark", new Vector3(0f, 1.085f, -2.725f),
                new Vector2(0.78f, 0.19f), new Vector3(-60f, 0f, 0f), wordmark);
            Wing(body, "Beam Wing", -2.66f, 0.56f, 0.24f, 0.86f, 18f,
                carbon, 0f, 0.01f, 0.92f, 0.02f, wingStations);
            Wing(body, "Beam Wing Upper", -2.74f, 0.66f, 0.20f, 0.78f, 24f,
                carbon, 0f, 0.01f, 0.92f, 0.02f, wingStations);
            for (int side = -1; side <= 1; side += 2)
            {
                ExtrudeZ(body, "Rear Endplate", new[]
                {
                    new Vector2(-2.36f, 0.78f), new Vector2(-2.40f, 1.10f),
                    new Vector2(-2.58f, 1.19f), new Vector2(-2.90f, 1.20f),
                    new Vector2(-2.94f, 0.82f), new Vector2(-2.62f, 0.74f)
                }, 0.022f, carbon, side * 0.52f);
                Part(body, "Rear Endplate Stripe",
                    new Vector3(side * 0.535f, 1.13f, -2.66f),
                    new Vector3(0.012f, 0.045f, 0.44f), new Vector3(-3f, 0f, 0f),
                    rb ? rbRed : accent);
                Decal(body, "Endplate Number", new Vector3(side * 0.537f, 0.97f, -2.66f),
                    new Vector2(0.34f, 0.24f), new Vector3(0f, side * 90f, 0f), NumberMat());
                int slots = detailed ? 3 : 2;
                for (int i = 0; i < slots; i++)
                    Part(body, "Rear Endplate Louvre",
                        new Vector3(side * 0.535f, 1.05f - i * 0.085f, -2.80f),
                        new Vector3(0.012f, 0.024f, 0.20f),
                        new Vector3(18f, 0f, 0f), black);
            }
            // Exhaust, wastegate pipes, dark tailpipe bore.
            Bar(body, new Vector3(0f, 0.63f, -2.48f), new Vector3(0f, 0.655f, -2.78f),
                0.052f, exhaustMetal);
            Bar(body, new Vector3(0f, 0.655f, -2.765f), new Vector3(0f, 0.66f, -2.795f),
                0.041f, black);
            for (int side = -1; side <= 1; side += 2)
                Bar(body, new Vector3(side * 0.11f, 0.59f, -2.50f),
                    new Vector3(side * 0.12f, 0.615f, -2.76f), 0.024f, exhaustMetal);
            // Rain light on the crash structure (all cars).
            ExtrudeZ(body, "Crash Structure", new[]
            {
                new Vector2(-2.52f, 0.42f), new Vector2(-2.88f, 0.44f),
                new Vector2(-2.88f, 0.66f), new Vector2(-2.54f, 0.64f)
            }, 0.030f, carbon);
            Part(body, "Rain Light Housing", new Vector3(0f, 0.555f, -2.875f),
                new Vector3(0.115f, 0.21f, 0.055f), Vector3.zero, carbon);
            Part(body, "Rain Light", new Vector3(0f, 0.555f, -2.905f),
                new Vector3(0.088f, 0.165f, 0.028f), Vector3.zero, RainMat());

            // ---- Suspension + brake ducts (all cars) ----
            Suspension(body, -0.84f, 1.74f, carbon, black, true, detailed);
            Suspension(body, 0.84f, 1.74f, carbon, black, true, detailed);
            Suspension(body, -0.84f, -1.80f, carbon, black, false, detailed);
            Suspension(body, 0.84f, -1.80f, carbon, black, false, detailed);

            // ---- Wheels: wide lathed tyres, covers, accent rim lip ----
            List<Transform> wheelList = new List<Transform>();
            wheelList.Add(Wheel(body, new Vector3(-0.88f, 0.37f, 1.74f), accent, detailed, 0.23f, 0.37f));
            wheelList.Add(Wheel(body, new Vector3(0.88f, 0.37f, 1.74f), accent, detailed, 0.23f, 0.37f));
            wheelList.Add(Wheel(body, new Vector3(-0.88f, 0.38f, -1.80f), accent, detailed, 0.26f, 0.38f));
            wheelList.Add(Wheel(body, new Vector3(0.88f, 0.38f, -1.80f), accent, detailed, 0.26f, 0.38f));
            wheels = wheelList.ToArray();

            // Merge static parts per material (wheels merged per pivot so
            // they can still spin). Blob shadow stays separate.
            foreach (Transform wheel in wheels) CombineChildren(wheel);
            CombineChildren(body);
            return root;
        }

        // ---------------- materials ----------------
        // Car paint is a dielectric with a clearcoat: near-zero metallic,
        // high gloss, environment reflection doing the work. A roughness
        // variation map breaks the highlight up so it stops reading as
        // moulded plastic.

        private static string ColorKey(Color c)
        {
            return Mathf.RoundToInt(c.r * 255f) + "," + Mathf.RoundToInt(c.g * 255f) +
                   "," + Mathf.RoundToInt(c.b * 255f);
        }

        private static Material Paint(Color color, Color stripe)
        {
            string key = "gloss|" + ColorKey(color) + "|" + ColorKey(stripe);
            Material cached;
            if (PaintCache.TryGetValue(key, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = LiveryTexture(color, stripe);
            mat.color = Color.white;
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(false));
            mat.SetTextureScale("_MetallicGlossMap", new Vector2(2f, 2f));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.06f);
            mat.SetFloat("_Glossiness", 0.92f);
            mat.SetFloat("_EnvMapIntensity", 0.95f);
            mat.SetFloat("_GlossyReflections", 1f);
            PaintCache[key] = mat;
            return mat;
        }

        // Matte paint (Red Bull-style navy) against glossy carbon.
        private static Material PaintMatte(Color color, Color stripe)
        {
            string key = "matte|" + ColorKey(color) + "|" + ColorKey(stripe);
            Material cached;
            if (PaintCache.TryGetValue(key, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = LiveryTexture(color, stripe);
            mat.color = Color.white;
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(true));
            mat.SetTextureScale("_MetallicGlossMap", new Vector2(2f, 2f));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.02f);
            mat.SetFloat("_Glossiness", 0.58f);
            mat.SetFloat("_EnvMapIntensity", 0.55f);
            mat.SetFloat("_GlossyReflections", 1f);
            PaintCache[key] = mat;
            return mat;
        }

        // Solid colour paint (accents, yellow/red, helmet): subtle flake
        // texture only — no repeating sponsor graphics on every part.
        private static Material PaintSolid(Color color)
        {
            string key = "solid|" + ColorKey(color);
            Material cached;
            if (PaintCache.TryGetValue(key, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = FlakeTexture();
            mat.mainTextureScale = new Vector2(3f, 3f);
            mat.color = color;
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(false));
            mat.SetTextureScale("_MetallicGlossMap", new Vector2(2f, 2f));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.05f);
            mat.SetFloat("_Glossiness", 0.90f);
            mat.SetFloat("_EnvMapIntensity", 0.90f);
            mat.SetFloat("_GlossyReflections", 1f);
            PaintCache[key] = mat;
            return mat;
        }

        // Metallic(R)/smoothness(A) variation map. Effective smoothness =
        // _Glossiness * alpha, so gloss paint lands ~0.72-0.92 and matte
        // ~0.38-0.58, varying panel to panel like real clearcoat/matte.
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
                float alpha = matte ? 0.65f + n * 0.35f : 0.78f + n * 0.22f;
                tex.SetPixel(x, y, new Color(0.85f + n * 0.15f, 0f, 0f, alpha));
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 4;
            tex.Apply();
            if (matte) matteGlossTexture = tex; else glossTexture = tex;
            return tex;
        }

        private static Texture2D FlakeTexture()
        {
            if (flakeTexture != null) return flakeTexture;
            const int s = 256;
            flakeTexture = new Texture2D(s, s, TextureFormat.RGB24, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float grain = ((x * 37 + y * 61) % 29) / 29f;
                float sparkle = ((x * 13 + y * 7) % 97) == 0 ? 0.10f : 0f;
                float v = 0.93f + grain * 0.07f + sparkle;
                flakeTexture.SetPixel(x, y, new Color(v, v, v));
            }
            flakeTexture.wrapMode = TextureWrapMode.Repeat;
            flakeTexture.filterMode = FilterMode.Trilinear;
            flakeTexture.anisoLevel = 4;
            flakeTexture.Apply();
            return flakeTexture;
        }

        // Livery paint texture, designed around the loft UVs:
        // u wraps the section (0 = +X flank, 0.25 = top, 0.5 = -X flank,
        // 0.75 = underside), v runs front (0) to rear (1). Clean base
        // with flake, panel-gap seams, a spine stripe, a sweeping flank
        // graphic and faint sponsor bars. Original graphics, no logos.
        private static Texture2D LiveryTexture(Color baseColor, Color stripe)
        {
            string key = ColorKey(baseColor) + "|" + ColorKey(stripe);
            Texture2D cached;
            if (LiveryCache.TryGetValue(key, out cached)) return cached;
            const int w = 512;
            const int h = 256;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            Color light = Color.Lerp(baseColor, Color.white, 0.55f);
            Color dark = Color.Lerp(baseColor, Color.black, 0.55f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float v = y / (float)h;
                // Curvature shading baked lightly: top catches light,
                // underside falls off, flanks sit between.
                float shade = 0.95f + 0.05f * Mathf.Sin(u * Mathf.PI * 2f);
                float grain = (((x * 31 + y * 57) % 19) / 19f - 0.5f) * 0.045f;
                Color c = baseColor * (shade + grain);
                // Underside shadow band.
                if (u > 0.66f && u < 0.84f) c = Color.Lerp(c, dark, 0.65f);
                // Spine stripe along the top centre.
                if (u > 0.228f && u < 0.272f && v > 0.04f && v < 0.97f) c = stripe;
                else if (u > 0.220f && u < 0.280f && v > 0.04f && v < 0.97f)
                    c = Color.Lerp(c, Color.white, 0.75f);
                // Sweeping flank graphic, mirrored on both sides.
                float sideU = Mathf.Min(Mathf.Abs(u), Mathf.Abs(u - 0.5f));
                sideU = Mathf.Min(sideU, Mathf.Abs(u - 1f));
                float sweep = 0.015f + v * 0.085f;
                if (Mathf.Abs(sideU - sweep) < 0.016f) c = light;
                else if (Mathf.Abs(sideU - sweep - 0.026f) < 0.007f) c = stripe;
                // Faint sponsor bars on the upper flank.
                if (sideU > 0.055f && sideU < 0.095f && v > 0.30f && v < 0.68f &&
                    ((int)(v * 90f) % 3) != 0)
                    c = Color.Lerp(c, Color.white, 0.55f);
                // Panel-gap seams across the body + flank crease line.
                if (Mathf.Abs(v - 0.20f) < 0.006f || Mathf.Abs(v - 0.42f) < 0.006f ||
                    Mathf.Abs(v - 0.64f) < 0.006f || Mathf.Abs(v - 0.84f) < 0.006f)
                    c *= 0.45f;
                if (Mathf.Abs(sideU - 0.125f) < 0.004f) c *= 0.7f;
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            LiveryCache[key] = tex;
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
                float weave = ((x / 6 + y / 6) % 2 == 0) ? 0.012f : 0f;
                Color c = new Color(0.032f + weave, 0.032f + weave, 0.042f + weave);
                float sweep = (x + y * 1.4f) / (float)w;
                bool letter = sweep > 0.16f && sweep < 0.94f &&
                    ((x / 36) % 2 == 0) && y > 46 && y < h - 46 &&
                    ((y / 28) % 3 != 0);
                if (letter) c = new Color(0.82f, 0.04f, 0.08f);
                if (y < 12 || y > h - 12) c = new Color(0.55f, 0.03f, 0.06f);
                if (y > h - 26 && y <= h - 20) c = Color.white;
                tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            tex.Apply();
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = tex;
            mat.SetFloat("_Metallic", 0.08f);
            mat.SetFloat("_Glossiness", 0.85f);
            mat.SetFloat("_EnvMapIntensity", 0.8f);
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
                    float v = 0.018f + ridge * 0.050f;
                    carbonTexture.SetPixel(x, y, new Color(v, v, v + 0.012f));
                    float slope = Mathf.Cos(phase * Mathf.PI) * 0.5f;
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
            mat.color = new Color(0.88f, 0.92f, 1.0f);
            mat.SetTexture("_BumpMap", carbonNormal);
            mat.SetTextureScale("_BumpMap", new Vector2(10f, 10f));
            mat.SetFloat("_BumpScale", 0.35f);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetTexture("_MetallicGlossMap", RoughnessTexture(false));
            mat.SetTextureScale("_MetallicGlossMap", new Vector2(3f, 3f));
            mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic", 0.15f);
            mat.SetFloat("_Glossiness", 0.82f);
            mat.SetFloat("_EnvMapIntensity", 0.75f);
            carbonMaterial = mat;
            return mat;
        }

        // Tyre texture: u wraps the circumference (repeated twice),
        // v crosses the width (0/1 = bead, 0.5 = tread centre).
        private static Texture2D TyreTexture()
        {
            if (tyreTexture != null) return tyreTexture;
            const int w = 512;
            const int h = 256;
            tyreTexture = new Texture2D(w, h, TextureFormat.RGB24, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y / (float)h;
                float edge = Mathf.Min(v, 1f - v); // 0 at bead, 0.5 centre
                float grain = ((x * 7 + y * 13) % 17) / 17f;
                float b = 0.026f + grain * 0.024f;
                Color c = new Color(b, b, b + 0.006f);
                // Sidewall radial ribs.
                if (edge < 0.16f && (x % 10) < 2) c *= 0.65f;
                // Worn tread band: lighter, grooved, pick-up speckle.
                if (edge > 0.20f)
                {
                    float wear = 0.030f + grain * 0.020f;
                    c = new Color(b + wear, b + wear, b + wear + 0.004f);
                    if ((x % 26) < 3) c = new Color(0.013f, 0.013f, 0.016f);
                    if (((x * 31 + y * 17) % 61) == 0)
                        c = new Color(0.10f, 0.10f, 0.11f);
                    // Shoulder wear ring.
                    if (edge < 0.24f) c = Color.Lerp(c, new Color(0.09f, 0.085f, 0.08f), 0.5f);
                }
                // Compound colour ring + raised lettering blocks on
                // both sidewalls (yellow one side, red the other).
                Color compound = v < 0.5f
                    ? new Color(0.58f, 0.46f, 0.07f)
                    : new Color(0.55f, 0.09f, 0.09f);
                if (edge > 0.115f && edge < 0.135f) c = compound;
                if (edge > 0.045f && edge < 0.105f)
                {
                    int block = x % 128;
                    bool letter = block < 88 && ((block / 11) % 2 == 0) &&
                        !(edge > 0.068f && edge < 0.082f && ((block / 11) % 4 == 2));
                    if (letter) c = compound * 0.92f;
                }
                tyreTexture.SetPixel(x, y, c);
            }
            tyreTexture.wrapMode = TextureWrapMode.Repeat;
            tyreTexture.filterMode = FilterMode.Trilinear;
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
                Color c = new Color(0.040f, 0.040f, 0.050f);
                if (r > 0.97f) c = new Color(0.30f, 0.31f, 0.35f);
                else if (r > 0.93f) c = new Color(0.45f, 0.07f, 0.08f);
                else if (r > 0.89f) c = new Color(0.50f, 0.40f, 0.09f);
                else if (r > 0.84f) c = new Color(0.07f, 0.07f, 0.09f);
                else if (r > 0.36f && Mathf.Abs(Mathf.Sin(ang * 5f)) < 0.26f)
                    c = new Color(0.15f, 0.16f, 0.19f);
                else if (r > 0.30f && r < 0.36f) c = new Color(0.10f, 0.10f, 0.12f);
                else if (r > 0.19f && r < 0.29f && Mathf.Abs(Mathf.Sin(ang * 10f)) < 0.32f)
                    c = new Color(0.24f, 0.25f, 0.28f);
                else if (r < 0.10f) c = new Color(0.42f, 0.06f, 0.06f);
                else if (r < 0.19f) c = new Color(0.19f, 0.20f, 0.23f);
                coverTexture.SetPixel(x, y, c);
            }
            coverTexture.filterMode = FilterMode.Trilinear;
            coverTexture.anisoLevel = 8;
            coverTexture.Apply();
            return coverTexture;
        }

        // Wordmark-like lettering bars on transparency, tinted per livery.
        private static Texture2D WordmarkTexture()
        {
            if (wordmarkTexture != null) return wordmarkTexture;
            const int w = 512;
            const int h = 128;
            wordmarkTexture = new Texture2D(w, h, TextureFormat.RGBA32, true);
            float[] widths = { 34f, 22f, 40f, 26f, 30f, 18f, 38f, 24f, 32f, 20f };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = 0f;
                // Letter bars with counters, like bold italic type.
                float cursor = 18f;
                for (int i = 0; i < widths.Length; i++)
                {
                    float lx = x - cursor - (y - h * 0.5f) * 0.22f;
                    if (lx > 0f && lx < widths[i] && y > 30 && y < 92)
                    {
                        bool counter = lx > widths[i] * 0.38f && lx < widths[i] * 0.68f &&
                            y > 52 && y < 74 && i % 3 != 1;
                        bool notch = y > 56 && y < 66 && i % 4 == 2;
                        if (!counter && !notch) a = 0.96f;
                    }
                    cursor += widths[i] + 13f;
                }
                if (y > 102 && y < 112 && x > 14 && x < w - 40) a = 0.9f;
                wordmarkTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            wordmarkTexture.filterMode = FilterMode.Trilinear;
            wordmarkTexture.anisoLevel = 8;
            wordmarkTexture.Apply();
            return wordmarkTexture;
        }

        private static Material WordmarkMat(Color tint)
        {
            Material cached;
            if (WordmarkCache.TryGetValue(tint, out cached)) return cached;
            Material mat = TrackBuilder.NewStandardMaterial("StandardTransparent");
            mat.mainTexture = WordmarkTexture();
            mat.color = tint;
            mat.SetFloat("_Glossiness", 0.65f);
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 3002;
            WordmarkCache[tint] = mat;
            return mat;
        }

        // Number panel: white plate, segmented dark digits.
        private static Material NumberMat()
        {
            if (numberMaterial != null) return numberMaterial;
            const int s = 256;
            numberTexture = new Texture2D(s, s, TextureFormat.RGB24, true);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                Color c = new Color(0.94f, 0.94f, 0.95f);
                if (x < 10 || x > s - 10 || y < 10 || y > s - 10)
                    c = new Color(0.08f, 0.08f, 0.10f);
                // Two block digits ("27") from segment rectangles.
                bool digit = DigitSegment(x, y, 42, 52, 66, 152, 2) ||
                             DigitSegment(x, y, 142, 52, 66, 152, 7);
                if (digit) c = new Color(0.05f, 0.05f, 0.08f);
                numberTexture.SetPixel(x, y, c);
            }
            numberTexture.filterMode = FilterMode.Trilinear;
            numberTexture.anisoLevel = 8;
            numberTexture.Apply();
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.mainTexture = numberTexture;
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetFloat("_Glossiness", 0.7f);
            numberMaterial = mat;
            return mat;
        }

        private static bool DigitSegment(int x, int y, int ox, int oy, int w, int h, int digit)
        {
            int t = 17;
            bool top = y > oy + h - t && x > ox && x < ox + w;
            bool mid = y > oy + h / 2 - t / 2 && y < oy + h / 2 + t / 2 && x > ox && x < ox + w;
            bool bot = y > oy && y < oy + t && x > ox && x < ox + w;
            bool ul = x > ox && x < ox + t && y > oy + h / 2 && y < oy + h;
            bool ur = x > ox + w - t && x < ox + w && y > oy + h / 2 && y < oy + h;
            bool ll = x > ox && x < ox + t && y > oy && y < oy + h / 2;
            bool lr = x > ox + w - t && x < ox + w && y > oy && y < oy + h / 2;
            switch (digit)
            {
                case 2: return top || ur || mid || ll || bot;
                case 7: return top || ur || lr;
                default: return top || mid || bot;
            }
        }

        private static Material RainMat()
        {
            if (rainMaterial != null) return rainMaterial;
            Material mat = TrackBuilder.NewStandardMaterial("StandardEmission");
            mat.color = new Color(0.55f, 0.03f, 0.03f);
            mat.SetFloat("_Glossiness", 0.5f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1.5f, 0.06f, 0.06f));
            rainMaterial = mat;
            return mat;
        }

        // Soft contact shadow: body ellipse + darker tyre patches.
        private static Material BlobMat()
        {
            if (blobMaterial != null) return blobMaterial;
            const int w = 256;
            const int h = 512;
            blobTexture = new Texture2D(w, h, TextureFormat.RGBA32, true);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float v = y / (float)h;
                float du = (u - 0.5f) / 0.46f;
                float dv = (v - 0.5f) / 0.485f;
                float d = du * du + dv * dv;
                float a = Mathf.Clamp01(1f - d);
                a = a * a * 0.40f;
                // Tyre contact patches (blob plane is 2.45 x 6.25 m,
                // centred z=0.08; wheels at x=+-0.88, z=1.74/-1.80).
                float[] patchU = { 0.141f, 0.859f };
                float[] patchV = { 0.766f, 0.199f };
                for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                {
                    float pu = (u - patchU[i]) / 0.085f;
                    float pv = (v - patchV[j]) / 0.045f;
                    float pd = pu * pu + pv * pv;
                    if (pd < 1f) a = Mathf.Max(a, (1f - pd) * 0.55f);
                }
                blobTexture.SetPixel(x, y, new Color(0f, 0f, 0f, a));
            }
            blobTexture.filterMode = FilterMode.Trilinear;
            blobTexture.Apply();
            Material mat = TrackBuilder.NewStandardMaterial("StandardTransparent");
            mat.mainTexture = blobTexture;
            mat.color = Color.white;
            mat.SetFloat("_Glossiness", 0f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.renderQueue = 2950;
            blobMaterial = mat;
            return mat;
        }

        // ---------------- geometry helpers ----------------

        private struct Section
        {
            public float Z;
            public float HalfWidth;
            public float YBottom;
            public float YTop;
            public float XOffset;
            public float TopPinch;    // width scale near the top (teardrop)
            public float BottomPinch; // width scale near the bottom (undercut)
            public float ExpX;        // superellipse exponents: smaller =
            public float ExpY;        // boxier, 1 = ellipse
            public float V;           // texture v along the loft
        }

        private static Section S(float z, float halfWidth, float yBottom, float yTop,
            float xOffset = 0f, float topPinch = 1f, float bottomPinch = 1f,
            float expX = 0.72f, float expY = 0.80f)
        {
            return new Section
            {
                Z = z, HalfWidth = halfWidth, YBottom = yBottom, YTop = yTop,
                XOffset = xOffset, TopPinch = topPinch, BottomPinch = bottomPinch,
                ExpX = expX, ExpY = expY, V = 0f
            };
        }

        private static float Catmull(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // Subdivide the section list with Catmull-Rom so lofted surfaces
        // curve through the sections instead of kinking at them.
        private static List<Section> SmoothSections(Section[] sections, int subdiv)
        {
            List<Section> result = new List<Section>();
            int n = sections.Length;
            if (n < 3 || subdiv < 2)
            {
                for (int i = 0; i < n; i++)
                {
                    Section s = sections[i];
                    s.V = n > 1 ? i / (float)(n - 1) : 0f;
                    result.Add(s);
                }
                return result;
            }
            for (int i = 0; i < n - 1; i++)
            {
                Section p0 = sections[Mathf.Max(i - 1, 0)];
                Section p1 = sections[i];
                Section p2 = sections[i + 1];
                Section p3 = sections[Mathf.Min(i + 2, n - 1)];
                for (int k = 0; k < subdiv; k++)
                {
                    float t = k / (float)subdiv;
                    Section s = new Section
                    {
                        Z = Catmull(p0.Z, p1.Z, p2.Z, p3.Z, t),
                        HalfWidth = Mathf.Max(0.012f,
                            Catmull(p0.HalfWidth, p1.HalfWidth, p2.HalfWidth, p3.HalfWidth, t)),
                        YBottom = Catmull(p0.YBottom, p1.YBottom, p2.YBottom, p3.YBottom, t),
                        YTop = Catmull(p0.YTop, p1.YTop, p2.YTop, p3.YTop, t),
                        XOffset = Catmull(p0.XOffset, p1.XOffset, p2.XOffset, p3.XOffset, t),
                        TopPinch = Mathf.Clamp(
                            Catmull(p0.TopPinch, p1.TopPinch, p2.TopPinch, p3.TopPinch, t), 0.3f, 1.1f),
                        BottomPinch = Mathf.Clamp(
                            Catmull(p0.BottomPinch, p1.BottomPinch, p2.BottomPinch, p3.BottomPinch, t), 0.3f, 1.1f),
                        ExpX = Mathf.Clamp(Catmull(p0.ExpX, p1.ExpX, p2.ExpX, p3.ExpX, t), 0.35f, 1f),
                        ExpY = Mathf.Clamp(Catmull(p0.ExpY, p1.ExpY, p2.ExpY, p3.ExpY, t), 0.35f, 1f),
                        V = (i + t) / (n - 1)
                    };
                    if (s.YTop < s.YBottom + 0.02f) s.YTop = s.YBottom + 0.02f;
                    result.Add(s);
                }
            }
            Section last = sections[n - 1];
            last.V = 1f;
            result.Add(last);
            return result;
        }

        // Loft asymmetric superellipse sections along Z. The seam column
        // is duplicated for clean UVs, then seam normals are welded so
        // no shading line appears. Caps use duplicated ring vertices.
        private static GameObject Loft(Transform parent, string name,
            Section[] sections, int radialSegments, Material material)
        {
            int seg = radialSegments;
            List<Section> rings = SmoothSections(sections, seg >= 20 ? 3 : 2);
            int ringCount = rings.Count;
            int stride = seg + 1;
            int capA = ringCount * stride;
            int capB = capA + seg;
            int centerA = capB + seg;
            int centerB = centerA + 1;
            Vector3[] verts = new Vector3[centerB + 1];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            for (int i = 0; i < ringCount; i++)
            {
                Section s = rings[i];
                float cy = (s.YBottom + s.YTop) * 0.5f;
                float ry = (s.YTop - s.YBottom) * 0.5f;
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    float cos = Mathf.Cos(a);
                    float sin = Mathf.Sin(a);
                    float px = Mathf.Sign(cos) * Mathf.Pow(Mathf.Abs(cos), s.ExpX);
                    float py = Mathf.Sign(sin) * Mathf.Pow(Mathf.Abs(sin), s.ExpY);
                    float pinch = py >= 0f
                        ? Mathf.Lerp(1f, s.TopPinch, py)
                        : Mathf.Lerp(1f, s.BottomPinch, -py);
                    verts[i * stride + j] = new Vector3(
                        s.XOffset + px * pinch * s.HalfWidth, cy + py * ry, s.Z);
                    uvs[i * stride + j] = new Vector2(j / (float)seg, s.V);
                }
            }
            for (int i = 0; i < ringCount - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * stride + j;
                int b = a + 1;
                int c = (i + 1) * stride + j;
                int d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            // End caps on duplicated ring vertices (flat cap shading,
            // clean flank normals).
            for (int j = 0; j < seg; j++)
            {
                verts[capA + j] = verts[j];
                uvs[capA + j] = new Vector2(0.5f, 0f);
                verts[capB + j] = verts[(ringCount - 1) * stride + j];
                uvs[capB + j] = new Vector2(0.5f, 1f);
                tris.Add(centerA); tris.Add(capA + j); tris.Add(capA + (j + 1) % seg);
                tris.Add(centerB); tris.Add(capB + (j + 1) % seg); tris.Add(capB + j);
            }
            Section first = rings[0];
            Section lastS = rings[ringCount - 1];
            verts[centerA] = new Vector3(first.XOffset,
                (first.YBottom + first.YTop) * 0.5f, first.Z);
            verts[centerB] = new Vector3(lastS.XOffset,
                (lastS.YBottom + lastS.YTop) * 0.5f, lastS.Z);
            uvs[centerA] = new Vector2(0.5f, 0f);
            uvs[centerB] = new Vector2(0.5f, 1f);

            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            WeldSeamNormals(mesh, ringCount, stride);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return MeshObject(parent, name, mesh, material);
        }

        // Average the normals of duplicated seam columns (first/last
        // vertex of each ring) so the UV seam is invisible in shading.
        private static void WeldSeamNormals(Mesh mesh, int ringCount, int stride)
        {
            Vector3[] normals = mesh.normals;
            for (int i = 0; i < ringCount; i++)
            {
                int a = i * stride;
                int b = a + stride - 1;
                Vector3 avg = (normals[a] + normals[b]).normalized;
                normals[a] = avg;
                normals[b] = avg;
            }
            mesh.normals = normals;
        }

        // Extrude a ZY profile (x = z, y = height) across X thickness.
        // Cap and wall vertices are duplicated for crisp panel edges.
        private static GameObject ExtrudeZ(Transform parent, string name,
            Vector2[] profile, float thickness, Material material, float xCenter = 0f)
        {
            int n = profile.Length;
            // Layout: capA n, capB n, wall 2n.
            Vector3[] verts = new Vector3[n * 4];
            Vector2[] uvs = new Vector2[n * 4];
            for (int i = 0; i < n; i++)
            {
                float x0 = xCenter - thickness * 0.5f;
                float x1 = xCenter + thickness * 0.5f;
                verts[i] = new Vector3(x0, profile[i].y, profile[i].x);
                verts[n + i] = new Vector3(x1, profile[i].y, profile[i].x);
                verts[2 * n + i] = verts[i];
                verts[3 * n + i] = verts[n + i];
                Vector2 uv = new Vector2(profile[i].x * 0.55f, profile[i].y * 0.55f);
                uvs[i] = uv;
                uvs[n + i] = uv;
                uvs[2 * n + i] = uv;
                uvs[3 * n + i] = uv;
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
                tris.Add(2 * n + i); tris.Add(2 * n + j); tris.Add(3 * n + j);
                tris.Add(2 * n + i); tris.Add(3 * n + j); tris.Add(3 * n + i);
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return MeshObject(parent, name, mesh, material);
        }

        // Airfoil wing element swept along span stations with tip taper,
        // rise and sweep. Pitch: positive = LE down / TE up (downforce).
        private static void Wing(Transform parent, string name, float zCenter,
            float y, float chord, float span, float pitchDeg, Material material,
            float xCenter = 0f, float tipRise = 0f, float tipChord = 1f,
            float tipSweep = 0f, int stations = 9, bool graphicUV = false)
        {
            // Profile loop: TE -> LE over the top, LE -> TE underneath.
            float[] topT = { 1f, 0.85f, 0.70f, 0.55f, 0.40f, 0.28f, 0.18f, 0.10f, 0.04f, 0f };
            float[] botT = { 0.04f, 0.10f, 0.18f, 0.28f, 0.40f, 0.55f, 0.70f, 0.85f, 1f };
            int profCount = topT.Length + botT.Length;
            float pitch = pitchDeg * Mathf.Deg2Rad;
            float cosP = Mathf.Cos(pitch);
            float sinP = Mathf.Sin(pitch);

            int capL = stations * profCount;
            int capR = capL + profCount;
            int centerL = capR + profCount;
            int centerR = centerL + 1;
            Vector3[] verts = new Vector3[centerR + 1];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();

            for (int sIdx = 0; sIdx < stations; sIdx++)
            {
                float s = stations > 1 ? sIdx / (float)(stations - 1) * 2f - 1f : 0f;
                float tip = Mathf.Pow(Mathf.Abs(s), 3f);
                float chordS = chord * Mathf.Lerp(1f, tipChord, tip);
                float yS = y + tipRise * tip;
                float zS = zCenter - tipSweep * tip;
                float xS = xCenter + s * span * 0.5f;
                for (int p = 0; p < profCount; p++)
                {
                    bool top = p < topT.Length;
                    float t = top ? topT[p] : botT[p - topT.Length];
                    // NACA-style thickness + camber line.
                    float thick = 5f * 0.11f * (0.2969f * Mathf.Sqrt(t) - 0.126f * t -
                        0.3516f * t * t + 0.2843f * t * t * t - 0.1036f * t * t * t * t);
                    float camber = 0.055f * Mathf.Sin(Mathf.Pow(t, 0.8f) * Mathf.PI);
                    float dz = chordS * (0.5f - t);
                    float dy = chordS * (camber + (top ? thick : -thick * 0.72f));
                    // Rotate profile by pitch (LE down, TE up).
                    float rz = dz * cosP - dy * sinP;
                    float ry = dz * sinP + dy * cosP;
                    int idx = sIdx * profCount + p;
                    verts[idx] = new Vector3(xS, yS + ry, zS + rz);
                    uvs[idx] = graphicUV
                        ? new Vector2((s + 1f) * 0.5f, p / (float)(profCount - 1))
                        : new Vector2(xS * 0.55f, (zS + rz) * 0.55f);
                }
            }
            for (int sIdx = 0; sIdx < stations - 1; sIdx++)
            for (int p = 0; p < profCount; p++)
            {
                int pNext = (p + 1) % profCount;
                int a = sIdx * profCount + p;
                int b = sIdx * profCount + pNext;
                int c = (sIdx + 1) * profCount + p;
                int d = (sIdx + 1) * profCount + pNext;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
            // Tip caps on duplicated profile vertices.
            for (int p = 0; p < profCount; p++)
            {
                verts[capL + p] = verts[p];
                uvs[capL + p] = uvs[p];
                verts[capR + p] = verts[(stations - 1) * profCount + p];
                uvs[capR + p] = uvs[(stations - 1) * profCount + p];
                int pNext = (p + 1) % profCount;
                tris.Add(centerL); tris.Add(capL + pNext); tris.Add(capL + p);
                tris.Add(centerR); tris.Add(capR + p); tris.Add(capR + pNext);
            }
            verts[centerL] = new Vector3(xCenter - span * 0.5f, y + tipRise, zCenter - tipSweep);
            verts[centerR] = new Vector3(xCenter + span * 0.5f, y + tipRise, zCenter - tipSweep);
            uvs[centerL] = new Vector2(0f, 0.5f);
            uvs[centerR] = new Vector2(1f, 0.5f);

            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            MeshObject(parent, name, mesh, material);
        }

        // Tube along a Catmull-Rom smoothed path (halo, steering rim,
        // rim lip). Parallel-transport frames avoid twist flips; the
        // seam column is duplicated and its normals welded.
        private static void Tube(Transform parent, string name, List<Vector3> path,
            float radius, Material material, int radialSegments, bool closed = false)
        {
            List<Vector3> pts = new List<Vector3>();
            int n = path.Count;
            int subdiv = radialSegments >= 10 ? 3 : 2;
            int spans = closed ? n : n - 1;
            for (int i = 0; i < spans; i++)
            {
                Vector3 p0 = path[(i - 1 + n) % n];
                Vector3 p1 = path[i % n];
                Vector3 p2 = path[(i + 1) % n];
                Vector3 p3 = path[(i + 2) % n];
                if (!closed)
                {
                    if (i == 0) p0 = p1;
                    if (i == spans - 1) p3 = p2;
                }
                for (int k = 0; k < subdiv; k++)
                {
                    float t = k / (float)subdiv;
                    pts.Add(new Vector3(
                        Catmull(p0.x, p1.x, p2.x, p3.x, t),
                        Catmull(p0.y, p1.y, p2.y, p3.y, t),
                        Catmull(p0.z, p1.z, p2.z, p3.z, t)));
                }
            }
            if (closed) pts.Add(pts[0]);
            else pts.Add(path[n - 1]);

            int rings = pts.Count;
            int seg = radialSegments;
            int stride = seg + 1;
            Vector3[] verts = new Vector3[rings * stride];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();
            Vector3 side = Vector3.right;
            for (int i = 0; i < rings; i++)
            {
                Vector3 tangent = i < rings - 1
                    ? (pts[i + 1] - pts[i]).normalized
                    : (pts[i] - pts[i - 1]).normalized;
                if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.forward;
                if (i == 0)
                {
                    side = Vector3.Cross(tangent, Vector3.up);
                    if (side.sqrMagnitude < 0.001f) side = Vector3.right;
                    side.Normalize();
                }
                else
                {
                    // Parallel transport: keep the previous side as
                    // perpendicular to the new tangent as possible.
                    side = (side - tangent * Vector3.Dot(side, tangent));
                    if (side.sqrMagnitude < 0.001f)
                        side = Vector3.Cross(tangent, Vector3.up);
                    side.Normalize();
                }
                Vector3 up = Vector3.Cross(side, tangent).normalized;
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2f;
                    verts[i * stride + j] = pts[i] +
                        (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                    uvs[i * stride + j] = new Vector2(j / (float)seg, i * 0.15f);
                }
            }
            for (int i = 0; i < rings - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * stride + j;
                int b = a + 1;
                int c = (i + 1) * stride + j;
                int d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            WeldSeamNormals(mesh, rings, stride);
            if (closed)
            {
                // Weld first/last ring normals too (same circle).
                Vector3[] normals = mesh.normals;
                for (int j = 0; j <= seg; j++)
                {
                    int a = j;
                    int b = (rings - 1) * stride + j;
                    Vector3 avg = (normals[a] + normals[b]).normalized;
                    normals[a] = avg;
                    normals[b] = avg;
                }
                mesh.normals = normals;
            }
            mesh.RecalculateTangents();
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

        // Flat decal quad in the XY plane, facing +Z before rotation.
        private static void Decal(Transform parent, string name, Vector3 pos,
            Vector2 size, Vector3 euler, Material material)
        {
            Vector3[] verts =
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f)
            };
            Vector2[] uvs =
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f)
            };
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            GameObject go = MeshObject(parent, name, mesh, material);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Decal strip following a curved flank: columns at given z with
        // matching surface x offsets, so lettering hugs the bodywork
        // instead of floating off (or sinking into) the bulge.
        private static void SideDecal(Transform parent, string name, int side,
            float centerY, float height, float[] zs, float[] xs, Material material)
        {
            int cols = zs.Length;
            Vector3[] verts = new Vector3[cols * 2];
            Vector2[] uvs = new Vector2[cols * 2];
            List<int> tris = new List<int>();
            for (int i = 0; i < cols; i++)
            {
                verts[i * 2] = new Vector3(side * xs[i], centerY - height * 0.5f, zs[i]);
                verts[i * 2 + 1] = new Vector3(side * xs[i], centerY + height * 0.5f, zs[i]);
                float u = i / (float)(cols - 1);
                // Texture reads front-to-rear on both flanks.
                uvs[i * 2] = new Vector2(side > 0 ? u : 1f - u, 0f);
                uvs[i * 2 + 1] = new Vector2(side > 0 ? u : 1f - u, 1f);
                if (i < cols - 1)
                {
                    int a = i * 2;
                    tris.Add(a); tris.Add(a + 2); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(a + 2); tris.Add(a + 3);
                }
            }
            Mesh mesh = new Mesh { name = name };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            GameObject go = MeshObject(parent, name, mesh, material);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Soft contact shadow plane under the car (y just above ground).
        private static void BlobShadow(Transform parent)
        {
            const float w = 2.45f;
            const float l = 6.25f;
            Vector3[] verts =
            {
                new Vector3(-w / 2f, 0f, -l / 2f), new Vector3(-w / 2f, 0f, l / 2f),
                new Vector3(w / 2f, 0f, l / 2f), new Vector3(w / 2f, 0f, -l / 2f)
            };
            Vector2[] uvs =
            {
                new Vector2(0f, 0f), new Vector2(0f, 1f),
                new Vector2(1f, 1f), new Vector2(1f, 0f)
            };
            Mesh mesh = new Mesh { name = "Contact Shadow" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            GameObject go = MeshObject(parent, "Contact Shadow", mesh, BlobMat());
            go.transform.localPosition = new Vector3(0f, 0.015f, 0.08f);
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Wishbone pairs, push/pull rod, track rod and brake duct on
        // every car; hero adds a duct deflector fin.
        private static void Suspension(Transform parent, float x, float z,
            Material carbon, Material black, bool front, bool detailed)
        {
            float sign = Mathf.Sign(x);
            float inX = sign * 0.32f;
            float r = detailed ? 0.023f : 0.021f;
            Bar(parent, new Vector3(inX, 0.56f, z - 0.30f), new Vector3(x, 0.49f, z), r, carbon);
            Bar(parent, new Vector3(inX, 0.56f, z + 0.30f), new Vector3(x, 0.49f, z), r, carbon);
            Bar(parent, new Vector3(inX, 0.25f, z - 0.32f), new Vector3(x, 0.27f, z), r, carbon);
            Bar(parent, new Vector3(inX, 0.25f, z + 0.32f), new Vector3(x, 0.27f, z), r, carbon);
            // Pushrod (front) / pullrod (rear) + track rod.
            Bar(parent, new Vector3(inX, front ? 0.70f : 0.32f, z + (front ? 0.16f : -0.16f)),
                new Vector3(x, 0.44f, z), 0.019f, carbon);
            Bar(parent, new Vector3(inX, 0.39f, z + (front ? -0.34f : 0.34f)),
                new Vector3(x, 0.39f, z), 0.017f, carbon);
            // Upright + brake duct with dark inlet face.
            Part(parent, "Upright", new Vector3(x, 0.38f, z),
                new Vector3(0.07f, 0.34f, 0.16f), Vector3.zero, carbon);
            Loft(parent, "Brake Duct", new[]
            {
                S(z + 0.17f, 0.095f, 0.27f, 0.53f, x - sign * 0.09f, topPinch: 0.85f),
                S(z - 0.17f, 0.095f, 0.27f, 0.53f, x - sign * 0.09f, topPinch: 0.85f)
            }, 10, carbon);
            Loft(parent, "Brake Duct Inlet", new[]
            {
                S(z + 0.185f, 0.070f, 0.32f, 0.48f, x - sign * 0.09f),
                S(z + 0.12f, 0.075f, 0.31f, 0.49f, x - sign * 0.09f)
            }, 10, black);
            if (detailed)
                Part(parent, "Duct Deflector",
                    new Vector3(x - sign * 0.16f, 0.55f, z + 0.10f),
                    new Vector3(0.02f, 0.16f, 0.34f),
                    new Vector3(0f, sign * 18f, 0f), carbon);
        }

        // Lathed tyre (sidewall bulge, rolled shoulder, flat crown),
        // recessed wheel cover, accent rim lip + centre nut, rotation
        // marker. Profile radii are fractions of the tyre radius so the
        // contact patch sits exactly on y=0 (pivot height = radius).
        private static Transform Wheel(Transform parent, Vector3 pos,
            Material accent, bool detailed, float halfWidth, float radius)
        {
            GameObject pivot = new GameObject("Wheel Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pos;

            int seg = detailed ? 40 : 26;
            float hw = halfWidth;
            // x across the width / radius, bead -> crown -> bead.
            float[] xs = { -0.92f, -1.00f, -0.97f, -0.86f, -0.68f, -0.35f, 0f,
                0.35f, 0.68f, 0.86f, 0.97f, 1.00f, 0.92f };
            float[] rs = { 0.68f, 0.80f, 0.90f, 0.965f, 0.992f, 0.999f, 1.00f,
                0.999f, 0.992f, 0.965f, 0.90f, 0.80f, 0.68f };
            int profilePts = xs.Length;
            int stride = seg + 1;
            Vector3[] verts = new Vector3[profilePts * stride];
            Vector2[] uvs = new Vector2[verts.Length];
            List<int> tris = new List<int>();
            for (int i = 0; i < profilePts; i++)
            for (int j = 0; j <= seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                float r = rs[i] * radius;
                verts[i * stride + j] = new Vector3(xs[i] * hw,
                    Mathf.Cos(a) * r, Mathf.Sin(a) * r);
                uvs[i * stride + j] = new Vector2(j / (float)seg * 2f,
                    (xs[i] + 1f) * 0.5f);
            }
            for (int i = 0; i < profilePts - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * stride + j;
                int b = a + 1;
                int c = (i + 1) * stride + j;
                int d = c + 1;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
            Mesh tyreMesh = new Mesh { name = "Tyre" };
            tyreMesh.vertices = verts;
            tyreMesh.uv = uvs;
            tyreMesh.triangles = tris.ToArray();
            tyreMesh.RecalculateNormals();
            WeldSeamNormals(tyreMesh, profilePts, stride);
            tyreMesh.RecalculateTangents();
            tyreMesh.RecalculateBounds();
            if (tyreMaterial == null)
            {
                tyreMaterial = TrackBuilder.NewStandardMaterial();
                tyreMaterial.mainTexture = TyreTexture();
                tyreMaterial.SetTexture("_MetallicGlossMap", RoughnessTexture(true));
                tyreMaterial.SetTextureScale("_MetallicGlossMap", new Vector2(4f, 1f));
                tyreMaterial.EnableKeyword("_METALLICGLOSSMAP");
                tyreMaterial.SetFloat("_Metallic", 0.0f);
                tyreMaterial.SetFloat("_Glossiness", 0.42f);
                tyreMaterial.SetFloat("_EnvMapIntensity", 0.35f);
            }
            MeshObject(pivot.transform, "Tyre", tyreMesh, tyreMaterial);

            // Wheel covers (outer on all cars, inner on the hero),
            // accent rim lip ring and centre nut.
            int outer = pos.x >= 0f ? 1 : -1;
            for (int side = -1; side <= 1; side += 2)
            {
                if (!detailed && side != outer) continue;
                GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                cover.name = "Wheel Cover";
                cover.transform.SetParent(pivot.transform, false);
                cover.transform.localPosition = new Vector3(side * (hw - 0.035f), 0f, 0f);
                cover.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                cover.transform.localScale = new Vector3(0.51f, 0.028f, 0.51f);
                if (coverMaterial == null)
                {
                    coverMaterial = TrackBuilder.NewStandardMaterial();
                    coverMaterial.mainTexture = CoverTexture();
                    coverMaterial.SetFloat("_Metallic", 0.30f);
                    coverMaterial.SetFloat("_Glossiness", 0.55f);
                    coverMaterial.SetFloat("_EnvMapIntensity", 0.6f);
                }
                cover.GetComponent<MeshRenderer>().sharedMaterial = coverMaterial;
                Object.Destroy(cover.GetComponent<Collider>());

                List<Vector3> lip = new List<Vector3>();
                int lipPts = detailed ? 28 : 20;
                for (int i = 0; i < lipPts; i++)
                {
                    float a = i / (float)lipPts * Mathf.PI * 2f;
                    lip.Add(new Vector3(side * (hw - 0.018f),
                        Mathf.Cos(a) * radius * 0.685f, Mathf.Sin(a) * radius * 0.685f));
                }
                Tube(pivot.transform, "Rim Lip", lip, 0.016f, accent,
                    detailed ? 8 : 6, true);
                Bar(pivot.transform, new Vector3(side * (hw - 0.045f), 0f, 0f),
                    new Vector3(side * (hw + 0.005f), 0f, 0f), 0.035f, accent);
            }

            // Accent marker stripe so rotation reads at speed (all cars).
            Part(pivot.transform, "Tyre Marker",
                new Vector3(0f, radius - 0.022f, 0f),
                new Vector3(hw * 1.55f, 0.045f, 0.085f), Vector3.zero, accent);
            return pivot.transform;
        }

        // Merge direct children sharing a material into one mesh each.
        // Wheel pivots and the contact shadow are left alone (the caller
        // merges each wheel pivot's children separately). This is what
        // makes full detail on all 22 cars affordable on iPhone WebGL:
        // ~25 draw calls per car instead of ~110.
        private static void CombineChildren(Transform parent)
        {
            Dictionary<Material, List<CombineInstance>> groups =
                new Dictionary<Material, List<CombineInstance>>();
            Dictionary<Material, List<GameObject>> members =
                new Dictionary<Material, List<GameObject>>();
            List<Transform> children = new List<Transform>();
            for (int i = 0; i < parent.childCount; i++)
                children.Add(parent.GetChild(i));

            foreach (Transform child in children)
            {
                if (child.name == "Wheel Pivot" || child.name == "Contact Shadow")
                    continue;
                MeshFilter filter = child.GetComponent<MeshFilter>();
                MeshRenderer renderer = child.GetComponent<MeshRenderer>();
                if (filter == null || renderer == null || filter.sharedMesh == null ||
                    renderer.sharedMaterial == null)
                    continue;
                Material mat = renderer.sharedMaterial;
                List<CombineInstance> list;
                if (!groups.TryGetValue(mat, out list))
                {
                    list = new List<CombineInstance>();
                    groups[mat] = list;
                    members[mat] = new List<GameObject>();
                }
                list.Add(new CombineInstance
                {
                    mesh = filter.sharedMesh,
                    transform = Matrix4x4.TRS(child.localPosition,
                        child.localRotation, child.localScale)
                });
                members[mat].Add(child.gameObject);
            }

            foreach (KeyValuePair<Material, List<CombineInstance>> pair in groups)
            {
                if (pair.Value.Count < 2) continue;
                Mesh combined = new Mesh
                {
                    name = "Combined",
                    indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
                };
                combined.CombineMeshes(pair.Value.ToArray(), true, true);
                combined.RecalculateTangents();
                combined.RecalculateBounds();
                GameObject go = MeshObject(parent, "Combined", combined, pair.Key);
                if (pair.Key.renderQueue >= 3000)
                {
                    // Decals: no shadow casting/receiving.
                    MeshRenderer renderer = go.GetComponent<MeshRenderer>();
                    renderer.shadowCastingMode =
                        UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                foreach (GameObject member in members[pair.Key])
                {
                    MeshFilter memberFilter = member.GetComponent<MeshFilter>();
                    Mesh memberMesh = memberFilter != null ? memberFilter.sharedMesh : null;
                    Object.DestroyImmediate(member);
                    if (memberMesh != null && memberMesh.name != "Cube" &&
                        memberMesh.name != "Cylinder" && memberMesh.name != "Sphere")
                        Object.DestroyImmediate(memberMesh);
                }
            }
        }
    }
}
