using System.Collections.Generic;
using UnityEngine;

namespace F1ManagerPrototype
{
    /// <summary>
    /// Procedural F1 car built from primitives. The hero car gets extra
    /// detail (halo, wings, sidepods, helmet, mirrors, rain light).
    /// Replace this with a licensed Blender/FBX model later: keep the same
    /// root orientation (+Z forward) and wheel pivot names.
    /// </summary>
    public static class CarFactory
    {
        public static GameObject CreateCar(Color livery, bool detailed, out Transform[] wheels)
        {
            GameObject root = new GameObject(detailed ? "Hero F1 Car" : "F1 Car");
            Material paint = Paint(livery);
            Material carbon = TrackBuilder.Flat(new Color(0.05f, 0.05f, 0.07f));
            Material accent = Paint(Color.Lerp(livery, Color.white, 0.45f));

            // Floor and main body. +Z is forward, car length about 5.6 m.
            Part(root.transform, "Floor", new Vector3(0f, 0.16f, 0f),
                new Vector3(1.9f, 0.10f, 5.2f), Vector3.zero, carbon);
            Part(root.transform, "Monocoque", new Vector3(0f, 0.48f, -0.35f),
                new Vector3(0.78f, 0.55f, 2.5f), Vector3.zero, paint);
            Part(root.transform, "Engine Cover", new Vector3(0f, 0.72f, -1.55f),
                new Vector3(0.55f, 0.62f, 1.9f), new Vector3(4f, 0f, 0f), paint);
            Part(root.transform, "Shark Fin", new Vector3(0f, 0.95f, -1.85f),
                new Vector3(0.07f, 0.55f, 1.5f), new Vector3(6f, 0f, 0f), accent);

            // Nose tapering to the front wing.
            Part(root.transform, "Nose", new Vector3(0f, 0.42f, 1.55f),
                new Vector3(0.34f, 0.30f, 1.9f), new Vector3(5f, 0f, 0f), paint);
            Part(root.transform, "Nose Tip", new Vector3(0f, 0.30f, 2.55f),
                new Vector3(0.22f, 0.18f, 0.7f), new Vector3(8f, 0f, 0f), accent);

            // Sidepods and cooling inlets.
            Part(root.transform, "Sidepod L", new Vector3(-0.62f, 0.42f, -0.75f),
                new Vector3(0.55f, 0.48f, 1.9f), Vector3.zero, paint);
            Part(root.transform, "Sidepod R", new Vector3(0.62f, 0.42f, -0.75f),
                new Vector3(0.55f, 0.48f, 1.9f), Vector3.zero, paint);
            if (detailed)
            {
                Part(root.transform, "Inlet L", new Vector3(-0.62f, 0.48f, 0.22f),
                    new Vector3(0.46f, 0.30f, 0.08f), Vector3.zero, carbon);
                Part(root.transform, "Inlet R", new Vector3(0.62f, 0.48f, 0.22f),
                    new Vector3(0.46f, 0.30f, 0.08f), Vector3.zero, carbon);
                Part(root.transform, "Bargeboard L", new Vector3(-0.85f, 0.35f, 0.75f),
                    new Vector3(0.05f, 0.45f, 0.9f), new Vector3(0f, 18f, 0f), carbon);
                Part(root.transform, "Bargeboard R", new Vector3(0.85f, 0.35f, 0.75f),
                    new Vector3(0.05f, 0.45f, 0.9f), new Vector3(0f, -18f, 0f), carbon);
            }

            // Front wing: main plane, flap and endplates.
            Part(root.transform, "Front Wing", new Vector3(0f, 0.14f, 2.78f),
                new Vector3(2.0f, 0.07f, 0.55f), new Vector3(-6f, 0f, 0f), carbon);
            Part(root.transform, "Front Flap", new Vector3(0f, 0.24f, 2.62f),
                new Vector3(1.9f, 0.05f, 0.35f), new Vector3(-22f, 0f, 0f), paint);
            Part(root.transform, "Front Endplate L", new Vector3(-0.98f, 0.28f, 2.72f),
                new Vector3(0.05f, 0.34f, 0.6f), Vector3.zero, paint);
            Part(root.transform, "Front Endplate R", new Vector3(0.98f, 0.28f, 2.72f),
                new Vector3(0.05f, 0.34f, 0.6f), Vector3.zero, paint);

            // Rear wing on a pylon.
            Part(root.transform, "Rear Pylon", new Vector3(0f, 0.78f, -2.45f),
                new Vector3(0.14f, 0.65f, 0.35f), Vector3.zero, carbon);
            Part(root.transform, "Rear Wing", new Vector3(0f, 1.08f, -2.62f),
                new Vector3(1.05f, 0.07f, 0.45f), new Vector3(18f, 0f, 0f), paint);
            Part(root.transform, "Rear Flap", new Vector3(0f, 1.24f, -2.78f),
                new Vector3(1.0f, 0.05f, 0.32f), new Vector3(34f, 0f, 0f), carbon);
            Part(root.transform, "Rear Endplate L", new Vector3(-0.54f, 1.08f, -2.66f),
                new Vector3(0.05f, 0.55f, 0.65f), Vector3.zero, paint);
            Part(root.transform, "Rear Endplate R", new Vector3(0.54f, 1.08f, -2.66f),
                new Vector3(0.05f, 0.55f, 0.65f), Vector3.zero, paint);
            Part(root.transform, "Diffuser", new Vector3(0f, 0.28f, -2.62f),
                new Vector3(1.05f, 0.35f, 0.35f), new Vector3(-18f, 0f, 0f), carbon);

            // Airbox and cockpit.
            Part(root.transform, "Airbox", new Vector3(0f, 1.02f, -0.72f),
                new Vector3(0.42f, 0.42f, 0.75f), Vector3.zero, paint);
            Part(root.transform, "Cockpit Opening", new Vector3(0f, 0.76f, 0.12f),
                new Vector3(0.52f, 0.16f, 0.95f), Vector3.zero, carbon);

            // Driver helmet.
            GameObject helmet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            helmet.name = "Driver Helmet";
            helmet.transform.SetParent(root.transform, false);
            helmet.transform.localPosition = new Vector3(0f, 0.88f, -0.05f);
            helmet.transform.localScale = Vector3.one * 0.42f;
            helmet.GetComponent<MeshRenderer>().sharedMaterial =
                Paint(detailed ? new Color(0.95f, 0.85f, 0.10f) : Color.white);
            Object.Destroy(helmet.GetComponent<Collider>());
            if (detailed)
            {
                Part(root.transform, "Visor", new Vector3(0f, 0.92f, 0.14f),
                    new Vector3(0.30f, 0.10f, 0.08f), Vector3.zero, carbon);
                Part(root.transform, "Mirror L", new Vector3(-0.52f, 0.82f, 0.42f),
                    new Vector3(0.20f, 0.10f, 0.05f), Vector3.zero, paint);
                Part(root.transform, "Mirror R", new Vector3(0.52f, 0.82f, 0.42f),
                    new Vector3(0.20f, 0.10f, 0.05f), Vector3.zero, paint);
                Part(root.transform, "Antenna", new Vector3(0.16f, 1.18f, 0.55f),
                    new Vector3(0.025f, 0.42f, 0.025f), Vector3.zero, carbon);
            }

            // Halo approximated with three bars.
            Bar(root.transform, new Vector3(0f, 0.78f, 0.62f),
                new Vector3(0f, 1.08f, 0.18f), 0.055f, carbon);
            Bar(root.transform, new Vector3(0f, 1.08f, 0.18f),
                new Vector3(-0.42f, 0.96f, -0.48f), 0.055f, carbon);
            Bar(root.transform, new Vector3(0f, 1.08f, 0.18f),
                new Vector3(0.42f, 0.96f, -0.48f), 0.055f, carbon);

            // Suspension arms.
            Suspension(root.transform, -0.82f, 1.72f, carbon);
            Suspension(root.transform, 0.82f, 1.72f, carbon);
            Suspension(root.transform, -0.82f, -1.78f, carbon);
            Suspension(root.transform, 0.82f, -1.78f, carbon);

            List<Transform> wheelList = new List<Transform>();
            wheelList.Add(Wheel(root.transform, new Vector3(-0.86f, 0.36f, 1.72f), accent));
            wheelList.Add(Wheel(root.transform, new Vector3(0.86f, 0.36f, 1.72f), accent));
            wheelList.Add(Wheel(root.transform, new Vector3(-0.86f, 0.37f, -1.78f), accent));
            wheelList.Add(Wheel(root.transform, new Vector3(0.86f, 0.37f, -1.78f), accent));
            wheels = wheelList.ToArray();

            if (detailed)
            {
                // Rain light.
                GameObject lightGo = Part(root.transform, "Rain Light",
                    new Vector3(0f, 0.62f, -2.86f), new Vector3(0.12f, 0.22f, 0.05f),
                    Vector3.zero, null);
                Material rain = TrackBuilder.Flat(new Color(0.9f, 0.05f, 0.05f), "StandardEmission");
                rain.EnableKeyword("_EMISSION");
                rain.SetColor("_EmissionColor", new Color(0.9f, 0.03f, 0.03f));
                lightGo.GetComponent<MeshRenderer>().sharedMaterial = rain;
            }
            return root;
        }

        private static Material Paint(Color color)
        {
            Material mat = TrackBuilder.NewStandardMaterial();
            mat.color = color;
            mat.SetFloat("_Metallic", 0.25f);
            mat.SetFloat("_Glossiness", 0.85f);
            return mat;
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
            go.name = "Halo Bar";
            go.transform.SetParent(parent, false);
            Vector3 mid = (from + to) * 0.5f;
            Vector3 dir = to - from;
            go.transform.localPosition = mid;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
            go.transform.localScale = new Vector3(radius * 2f, dir.magnitude * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(go.GetComponent<Collider>());
        }

        private static void Suspension(Transform parent, float x, float z, Material carbon)
        {
            float sign = Mathf.Sign(x);
            Bar(parent, new Vector3(sign * 0.30f, 0.52f, z - 0.28f),
                new Vector3(x, 0.42f, z), 0.028f, carbon);
            Bar(parent, new Vector3(sign * 0.30f, 0.52f, z + 0.28f),
                new Vector3(x, 0.42f, z), 0.028f, carbon);
            Bar(parent, new Vector3(sign * 0.30f, 0.28f, z),
                new Vector3(x, 0.30f, z), 0.028f, carbon);
        }

        private static Transform Wheel(Transform parent, Vector3 pos, Material accent)
        {
            GameObject pivot = new GameObject("Wheel Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.localPosition = pos;

            GameObject tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tyre.name = "Tyre";
            tyre.transform.SetParent(pivot.transform, false);
            tyre.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            tyre.transform.localScale = new Vector3(0.72f, 0.20f, 0.72f);
            tyre.GetComponent<MeshRenderer>().sharedMaterial =
                TrackBuilder.Flat(new Color(0.03f, 0.03f, 0.035f));
            Object.Destroy(tyre.GetComponent<Collider>());

            GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cover.name = "Wheel Cover";
            cover.transform.SetParent(pivot.transform, false);
            cover.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cover.transform.localScale = new Vector3(0.44f, 0.215f, 0.44f);
            cover.GetComponent<MeshRenderer>().sharedMaterial =
                TrackBuilder.Flat(new Color(0.12f, 0.12f, 0.14f));
            Object.Destroy(cover.GetComponent<Collider>());

            // Coloured ring so rotation is visible.
            GameObject marker = Part(pivot.transform, "Tyre Marker",
                new Vector3(0f, 0.30f, 0f), new Vector3(0.43f, 0.10f, 0.10f),
                Vector3.zero, accent);
            marker.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            return pivot.transform;
        }
    }
}
