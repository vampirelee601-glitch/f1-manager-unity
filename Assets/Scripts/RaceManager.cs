using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace F1ManagerPrototype
{
    public enum PaceMode { Attack, Balanced, SaveTyres }
    public enum CameraMode { Chase, Broadcast, Onboard, Helicopter }

    public class Racer
    {
        public string Team;
        public string Code;
        public Color Livery;
        public bool IsPlayer;
        public bool IsHero;
        public float Distance;
        public float SpeedKmh;
        public float BasePace;
        public float TyreWear;
        public float Lateral;
        public float PitTimer;
        public int PitStops;
        public Transform Root;
        public Transform[] Wheels;
        public int Position;
        public float WheelAngle;
        public float PrevSpeed;
        public float TargetSpeedKmh;
        public float LateralTarget;
        public float LateralRate;
        public float AlongsideTimer;
    }

    /// <summary>
    /// Runtime bootstrap + race simulation + pit-wall HUD.
    /// The whole prototype scene is generated procedurally so the project does
    /// not depend on fragile hand-authored scene data.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        private const int TotalLaps = 12;
        // Car footprint (CarFactory: front wing span 2.08 m, nose z=3.18,
        // rear wing z=-2.97, tyre radius 0.38 m). Separation rules below
        // are built on these numbers, not on the visual mesh bounds.
        private const float MinLongGap = 6.5f;       // centre-to-centre, same lane
        private const float LateralClearance = 2.2f; // >= this may run alongside
        private const float LateralPassOffset = 2.7f;
        private const float TrackLateralLimit = 4.55f; // wing stays on 14 m asphalt
        private const float AsphaltHeight = 0.03f;   // TrackBuilder asphalt ribbon
        private readonly List<Racer> racers = new List<Racer>();
        private TrackData track;
        private Camera cam;
        private PaceMode paceMode = PaceMode.Balanced;
        private CameraMode cameraMode = CameraMode.Chase;
        private bool holdPosition;
        private bool swapRequested;
        private Racer swapLeader;
        private Racer holdLeader;
        private float raceTime;
        private float hudTimer;
        private float radioTimer;

        private Text timingText;
        private Text heroText;
        private Text radioText;
        private Text modeText;
        private RawImage minimap;
        private CanvasScaler hudScaler;
        private Image speedOverlay;
        private int lastScreenWidth;
        private int lastScreenHeight;
        private Texture2D minimapTexture;
        private Color32[] minimapBase;
        private RectTransform towerRt;
        private RectTransform heroRt;
        private RectTransform mapRt;
        private RectTransform barRt;
        private RectTransform radioRt;
        private RectTransform modeRt;
        private Image rpmFill;
        private Text drsText;
        private Text sectorText;
        private RectTransform sectorRt;
        private RawImage sunGlare;
        private static readonly Vector3 SunDirection =
            new Vector3(0.90f, 0.26f, -0.34f).normalized;
        private bool layoutPortrait;
        private bool layoutInit;
        private Vector3 broadcastLook;
        private bool broadcastInit;
        private GridLayoutGroup orderGrid;
        private RectTransform fullscreenRt;
        private Text fullscreenText;
        private RectTransform rotateRt;
        private readonly List<Text> orderButtonTexts = new List<Text>();
        // Team-selection menu state. The race does not simulate until
        // START RACE is tapped; MENU returns here with a clean reset.
        private int selectedTeam = 1; // Ferrari until the player picks.
        private bool raceStarted;
        private bool raceFinished;
        private float menuOrbit = 0.75f; // front three-quarter view
        private Racer detailedRacer;
        private GameObject menuRoot;
        private Text menuTitleText;
        private Text menuInfoText;
        private Image menuAccentImage;
        private Image startButtonImage;
        private Text startButtonText;
        private GridLayoutGroup teamGrid;
        private RectTransform teamGridRt;
        private RectTransform menuButtonRt;
        private Text menuButtonText;
        private readonly List<Image> teamRowImages = new List<Image>();
        private readonly List<Text> teamRowTexts = new List<Text>();
        private readonly List<string> teamRowLabels = new List<string>();
        private readonly List<GameObject> raceHudObjects = new List<GameObject>();
        private readonly List<Image> accentStrips = new List<Image>();

        private static readonly string[] TeamNames =
        {
            "McLaren", "Ferrari", "Red Bull", "Mercedes", "Aston Martin",
            "Alpine", "Williams", "Racing Bulls", "Audi", "Haas", "Cadillac"
        };

        private static readonly string[,] DriverCodes =
        {
            { "NOR", "PIA" }, { "LEC", "HAM" }, { "VER", "LAW" },
            { "RUS", "ANT" }, { "ALO", "STR" }, { "GAS", "COL" },
            { "ALB", "SAI" }, { "HAD", "LIN" }, { "HUL", "BOR" },
            { "OCO", "BEA" }, { "PER", "BOT" }
        };

        private static readonly Color[] TeamColors =
        {
            new Color(0.92f, 0.45f, 0.08f), new Color(0.78f, 0.04f, 0.07f),
            new Color(0.07f, 0.10f, 0.32f), new Color(0.62f, 0.66f, 0.68f),
            new Color(0.02f, 0.32f, 0.24f), new Color(0.08f, 0.24f, 0.72f),
            new Color(0.08f, 0.30f, 0.78f), new Color(0.24f, 0.42f, 0.88f),
            new Color(0.48f, 0.48f, 0.51f), new Color(0.84f, 0.84f, 0.84f),
            new Color(0.10f, 0.10f, 0.12f)
        };

        private void Awake()
        {
            Application.targetFrameRate = 60;
            // Do NOT force Screen.orientation: on iOS Safari WebGL that can
            // freeze the player when the phone rotates. The HUD adapts to
            // portrait/landscape instead (see AdaptHudToScreen).
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            QualitySettings.antiAliasing = 4;
            QualitySettings.shadowDistance = 260f;
            QualitySettings.shadowCascades = 4;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.pixelLightCount = 1;
            QualitySettings.lodBias = 1.4f;
            SetupEnvironment();
            track = TrackBuilder.Build(transform);
            CreateRacers();
            BuildHud();
            EnterMenu();
        }

        private void SetupEnvironment()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Golden hour: warm haze swallowing the far end of the circuit.
            RenderSettings.fogColor = new Color(0.92f, 0.82f, 0.68f);
            RenderSettings.fogStartDistance = 200f;
            RenderSettings.fogEndDistance = 1150f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.80f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.85f, 0.78f, 0.68f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.32f, 0.24f);
            RenderSettings.ambientIntensity = 0.95f;
            // Procedural sky/ground cubemap so glossy paint has something
            // to reflect (no reflection probe cost at runtime).
            RenderSettings.defaultReflectionMode =
                UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflection = MakeSkyCubemap();
            RenderSettings.reflectionIntensity = 1.30f;

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.78f, 0.85f, 0.92f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1200f;
            cam.fieldOfView = 66f;
            camGo.AddComponent<AudioListener>();

            GameObject sunGo = new GameObject("Sun");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.85f;
            sun.color = new Color(1f, 0.82f, 0.62f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.25f;
            // Low sun ahead of the main straight: long shadows toward camera,
            // warm rim light on the cars, like the reference screenshot.
            sunGo.transform.rotation = Quaternion.Euler(15f, -102f, 0f);
            BuildSkyDome();
        }

        // Gradient sky dome: inverted sphere (Cull Off) with an emissive
        // gradient texture cloned from the Resources StandardEmission
        // template, so no shader asset is needed and nothing is stripped.
        // Emissive = unlit look; pale fog only softens it toward horizon.
        private void BuildSkyDome()
        {
            const int h = 256;
            Texture2D tex = new Texture2D(4, h, TextureFormat.RGB24, false);
            Color horizon = new Color(0.98f, 0.84f, 0.64f);
            Color pale = new Color(0.92f, 0.88f, 0.80f);
            Color lightBlue = new Color(0.72f, 0.82f, 0.92f);
            Color zenith = new Color(0.45f, 0.65f, 0.88f);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1); // 0 = bottom, 1 = top
                Color c;
                if (v < 0.48f) c = Color.Lerp(horizon, pale, v / 0.48f);
                else if (v < 0.62f) c = Color.Lerp(pale, lightBlue, (v - 0.48f) / 0.14f);
                else c = Color.Lerp(lightBlue, zenith, (v - 0.62f) / 0.38f);
                for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply();

            Material mat = TrackBuilder.NewStandardMaterial("StandardEmission");
            if (mat == null) return;
            mat.color = Color.black;
            mat.SetTexture("_EmissionMap", tex);
            // >1 compensates fog blending so the blue survives at distance.
            mat.SetColor("_EmissionColor", new Color(1.35f, 1.35f, 1.35f));
            mat.SetFloat("_Cull", 0f); // CullMode.Off: see inside of sphere
            mat.SetFloat("_Glossiness", 0f);
            mat.SetFloat("_Metallic", 0f);

            GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "Sky Dome";
            dome.transform.SetParent(transform, false);
            // Centred on the circuit; radius 700 encloses the ground plane
            // (900x700) and stays inside the 1200 far plane from any camera.
            dome.transform.position = new Vector3(80f, 0f, 80f);
            dome.transform.localScale = new Vector3(1400f, 1400f, 1400f);
            MeshRenderer renderer = dome.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Object.Destroy(dome.GetComponent<Collider>());
        }

        private static Cubemap MakeSkyCubemap()
        {
            const int size = 64;
            Cubemap cube = new Cubemap(size, TextureFormat.RGB24, true);
            Color[] pixels = new Color[size * size];
            for (int face = 0; face < 6; face++)
            {
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = y / (float)(size - 1);
                    Color c;
                    if (face == 2) c = new Color(0.55f, 0.70f, 0.90f);       // up
                    else if (face == 3) c = new Color(0.30f, 0.27f, 0.19f);  // down
                    else
                        c = Color.Lerp(new Color(0.55f, 0.50f, 0.42f),
                            new Color(0.90f, 0.86f, 0.78f),
                            Mathf.Clamp01(v * 1.4f - 0.15f));
                    // Sun glint on one side face for paint highlights.
                    if (face == 0)
                    {
                        float d = Vector2.Distance(
                            new Vector2(x, y), new Vector2(size * 0.72f, size * 0.78f));
                        if (d < size * 0.22f) c = Color.Lerp(c, new Color(1f, 0.88f, 0.68f), 0.92f);
                    }
                    pixels[y * size + x] = c;
                }
                cube.SetPixels(pixels, (CubemapFace)face);
            }
            cube.Apply();
            return cube;
        }

        private void CreateRacers()
        {
            int grid = 0;
            for (int team = 0; team < TeamNames.Length; team++)
            {
                for (int d = 0; d < 2; d++)
                {
                    bool isPlayer = team == selectedTeam;
                    bool isHero = isPlayer && d == 0;
                    Transform[] wheels;
                    GameObject car = CarFactory.CreateCar(
                        TeamColors[team], isHero, out wheels);
                    car.name = TeamNames[team] + " " + DriverCodes[team, d];
                    car.transform.SetParent(transform, false);

                    Racer r = new Racer
                    {
                        Team = TeamNames[team],
                        Code = DriverCodes[team, d],
                        Livery = TeamColors[team],
                        IsPlayer = isPlayer,
                        IsHero = isHero,
                        // Staggered grid: 9 m slots, alternating sides, so
                        // no pair starts inside the 6.5 m same-lane gap even
                        // before the separation solver first runs.
                        Distance = -grid * 9f,
                        SpeedKmh = 0f,
                        BasePace = 1.015f - team * 0.004f + (d == 0 ? 0.004f : 0f)
                                   + Random.Range(-0.003f, 0.003f),
                        TyreWear = Random.Range(0f, 4f),
                        Lateral = (grid % 2 == 0 ? -2.35f : 2.35f),
                        LateralTarget = (grid % 2 == 0 ? -2.35f : 2.35f),
                        LateralRate = 1.5f,
                        Root = car.transform,
                        Wheels = wheels,
                        Position = grid + 1
                    };
                    racers.Add(r);
                    if (isHero) detailedRacer = r;
                    grid++;
                }
            }
            UpdateCarTransforms(0f);
        }

        private void Update()
        {
            AdaptHudToScreen();
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!raceStarted)
            {
                // Menu: field sits on the grid, camera slowly orbits the
                // selected team's lead car. No simulation, no race HUD.
                UpdateMenuCamera(dt);
                UpdateSunGlare();
                return;
            }
            raceTime += dt;
            Simulate(dt);
            UpdateCarTransforms(dt);
            UpdateCamera(dt);
            CheckFinish();

            hudTimer -= dt;
            if (hudTimer <= 0f)
            {
                hudTimer = 0.2f;
                UpdateHud();
            }
            if (radioTimer > 0f) radioTimer -= dt;
        }

        private void Simulate(float dt)
        {
            // Sub-step so the separation solver stays stable even if a
            // WebGL frame hitches: at most ~17 ms of travel per solve.
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.0167f), 1, 3);
            float h = dt / steps;
            for (int s = 0; s < steps; s++) SimulateStep(h);
        }

        private void SimulateStep(float dt)
        {
            // Player team orders.
            float playerPace = paceMode == PaceMode.Attack ? 1.025f
                : paceMode == PaceMode.SaveTyres ? 0.975f : 1.0f;
            float wearRate = paceMode == PaceMode.Attack ? 0.55f
                : paceMode == PaceMode.SaveTyres ? 0.16f : 0.32f;

            // 1) Desired speed for every car, before traffic is considered.
            foreach (Racer r in racers)
            {
                float curvature = track.CurvatureAhead(r.Distance + 55f);
                float cornerLimit = Mathf.Lerp(318f, 105f, Mathf.Clamp01(curvature * 2.4f));
                float pace = r.BasePace;
                if (r.IsPlayer) pace *= playerPace;
                if (swapRequested && r.IsPlayer && swapLeader != null)
                {
                    // Trailing teammate gets a clear run; leader lifts slightly.
                    pace *= r == swapLeader ? 0.965f : 1.045f;
                }
                float tyrePenalty = 1f - Mathf.Clamp01(r.TyreWear / 100f) * 0.07f;
                float target = cornerLimit * pace * tyrePenalty;

                if (r.PitTimer > 0f)
                {
                    r.PitTimer -= dt;
                    target = Mathf.Min(target, 60f);
                    if (r.PitTimer <= 0f)
                    {
                        r.TyreWear = 0f;
                        SetRadio("Engineer: " + r.Code + " pit stop done, fresh tyres.");
                    }
                }
                r.TargetSpeedKmh = target;
            }

            // 2) Lateral intent (racing line / overtake / team orders),
            //    then smooth traffic speed matching. A car may only close
            //    right up to the car ahead once it has lateral clearance;
            //    until then its target speed is capped to the leader's
            //    speed plus a closing allowance that shrinks to zero (then
            //    negative) as the gap approaches the following distance,
            //    which grows in corners so compression is absorbed by
            //    lifting early instead of by interpenetration.
            foreach (Racer r in racers) ChooseLateralTarget(r);
            ApplyTrafficCaps(dt);

            // 3) Integrate speed, progress and lateral position. Lateral
            //    moves are guarded so a car can never drift sideways into
            //    a car it is alongside.
            foreach (Racer r in racers)
            {
                float accel = r.TargetSpeedKmh > r.SpeedKmh ? 62f : 165f;
                r.SpeedKmh = Mathf.MoveTowards(r.SpeedKmh, r.TargetSpeedKmh, accel * dt);
                r.Distance += r.SpeedKmh / 3.6f * dt;
                if (r.IsPlayer) r.TyreWear += wearRate * dt;
                else r.TyreWear += 0.30f * dt;
                float prevLat = r.Lateral;
                float newLat = Mathf.MoveTowards(r.Lateral, r.LateralTarget,
                    r.LateralRate * dt);
                r.Lateral = Mathf.Clamp(GuardLateralMove(r, prevLat, newLat),
                    -TrackLateralLimit, TrackLateralLimit);
            }

            // 4) Hard separation projection, sorted by progress: the
            //    guarantee behind the smooth caps above.
            ResolveSeparation(dt);

            if (swapRequested && swapLeader != null)
            {
                Racer currentLeader = Hero();
                if (currentLeader != swapLeader)
                {
                    swapRequested = false;
                    swapLeader = null;
                    SetRadio("Engineer: Position swap complete. Thank you.");
                }
            }

            List<Racer> sorted = new List<Racer>(racers);
            sorted.Sort((x, y) => y.Distance.CompareTo(x.Distance));
            for (int i = 0; i < sorted.Count; i++) sorted[i].Position = i + 1;
        }

        // Signed longitudinal gap from behind to ahead along the lap,
        // wrap-aware so a leader about to lap a slow car still sees it
        // as the car in front on the road.
        private float GapAhead(Racer behind, Racer ahead)
        {
            float diff = ahead.Distance - behind.Distance;
            if (diff > track.Length * 0.5f) diff -= track.Length;
            else if (diff < -track.Length * 0.5f) diff += track.Length;
            return diff;
        }

        private bool FindAhead(Racer r, float maxGap, out Racer ahead, out float gap)
        {
            ahead = null;
            gap = float.MaxValue;
            foreach (Racer o in racers)
            {
                if (o == r) continue;
                float g = GapAhead(r, o);
                if (g > 0.01f && g <= maxGap && g < gap)
                {
                    gap = g;
                    ahead = o;
                }
            }
            return ahead != null;
        }

        // Side to pass on: keep the side already offset toward, else the
        // side with room. Returns 0 when neither side gives clearance
        // (queue behind instead of squeezing through).
        private int ChoosePassSide(Racer r, Racer ahead)
        {
            float rel = r.Lateral - ahead.Lateral;
            int pref = rel > 0.7f ? 1 : rel < -0.7f ? -1
                : (ahead.Lateral >= 0f ? -1 : 1);
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? pref : -pref;
                float dest = Mathf.Clamp(ahead.Lateral + side * LateralPassOffset,
                    -4.45f, 4.45f);
                if (Mathf.Abs(dest - ahead.Lateral) >= 2.35f) return side;
            }
            return 0;
        }

        private void ChooseLateralTarget(Racer r)
        {
            // Gentle racing-line wander so the field does not look railed.
            float desired = Mathf.Sin(r.Distance * 0.012f + r.Position) * 2.35f;
            r.LateralRate = 1.5f;

            // SWAP: trailer moves out to a clear lane, leader pulls to the
            // opposite side and holds it. Neither fights for the same line.
            if (swapRequested && swapLeader != null && r.IsPlayer)
            {
                Racer leader = swapLeader;
                Racer trailer = OtherPlayer(leader);
                int side = ChoosePassSide(trailer, leader);
                if (side == 0) side = leader.Lateral >= 0f ? -1 : 1;
                if (r == trailer)
                {
                    desired = Mathf.Clamp(leader.Lateral + side * LateralPassOffset,
                        -4.45f, 4.45f);
                    r.LateralRate = 3.4f;
                }
                else
                {
                    desired = -side * 3.2f;
                    r.LateralRate = 2.2f;
                }
                r.LateralTarget = desired;
                return;
            }

            // HOLD: trailer tucks in directly behind its teammate.
            if (holdPosition && holdLeader != null && r.IsPlayer && r != holdLeader)
            {
                r.LateralTarget = Mathf.Clamp(holdLeader.Lateral, -4.45f, 4.45f);
                r.LateralRate = 2.6f;
                return;
            }

            Racer ahead;
            float gap;
            if (FindAhead(r, 60f, out ahead, out gap))
            {
                float closing = r.TargetSpeedKmh - ahead.SpeedKmh;
                // Start moving out early when closing fast (e.g. on a
                // pitting car) so clearance exists before arrival.
                float trigger = Mathf.Clamp(16f + Mathf.Max(0f, closing) * 0.45f,
                    16f, 52f);
                bool wantsPass = closing > 5f || ahead.PitTimer > 0f ||
                                 (gap < 10.5f && closing > 1.5f);
                if (gap < trigger && wantsPass)
                {
                    int side = ChoosePassSide(r, ahead);
                    if (side != 0)
                    {
                        desired = Mathf.Clamp(
                            ahead.Lateral + side * LateralPassOffset, -4.45f, 4.45f);
                        r.LateralRate = 3.1f;
                    }
                    else
                    {
                        desired = ahead.Lateral; // no room: queue behind
                    }
                }
                else if (gap < 17f &&
                         Mathf.Abs(r.Lateral - ahead.Lateral) < LateralClearance)
                {
                    // Following: settle onto the leader's line instead of
                    // wandering across its rear wing.
                    desired = Mathf.Lerp(desired, ahead.Lateral, 0.65f);
                }
            }
            r.LateralTarget = Mathf.Clamp(desired, -4.45f, 4.45f);
        }

        private void ApplyTrafficCaps(float dt)
        {
            foreach (Racer r in racers)
            {
                // Stalled alongside with no pace advantage: lift and tuck
                // back in rather than blocking the road side by side.
                Racer nearest;
                float nearestGap;
                bool hasAhead = FindAhead(r, 70f, out nearest, out nearestGap);
                bool swapTrailer = swapRequested && swapLeader != null &&
                                   r.IsPlayer && r != swapLeader;
                if (hasAhead && nearestGap < MinLongGap &&
                    Mathf.Abs(r.Lateral - nearest.Lateral) >= LateralClearance &&
                    !swapTrailer &&
                    r.TargetSpeedKmh < nearest.SpeedKmh + 3f)
                {
                    r.AlongsideTimer += dt;
                    if (r.AlongsideTimer > 7f)
                        r.TargetSpeedKmh = Mathf.Min(r.TargetSpeedKmh,
                            Mathf.Max(0f, nearest.SpeedKmh - 14f));
                }
                else
                {
                    r.AlongsideTimer = 0f;
                }

                // Speed matching against EVERY car ahead in the same lane
                // (not just the nearest), so a third car cannot close on
                // the leader while alongside the car between them.
                float curvature01 = Mathf.Clamp01(
                    track.CurvatureAhead(r.Distance + 55f) * 2.4f);
                float desiredGap = MinLongGap + 1.3f + curvature01 * 2.7f;
                foreach (Racer o in racers)
                {
                    if (o == r) continue;
                    float gap = GapAhead(r, o);
                    if (gap <= 0.01f || gap > 70f) continue;
                    if (Mathf.Abs(r.Lateral - o.Lateral) >= LateralClearance)
                        continue; // clear lane: free to pass
                    float allowedClosing = Mathf.Clamp(
                        (gap - desiredGap) * 2.4f, -18f, 55f);
                    float cap = o.SpeedKmh + allowedClosing;
                    // Already moving out to pass and still room to arrive:
                    // allow a little extra closing so the move develops.
                    if (Mathf.Abs(r.LateralTarget - o.Lateral) >= 2.35f &&
                        gap > MinLongGap + 1.5f)
                        cap += 12f;
                    r.TargetSpeedKmh = Mathf.Min(r.TargetSpeedKmh,
                        Mathf.Max(0f, cap));
                }

                // HOLD: trailer may close to ~9 m and no further; if it is
                // alongside when the order is given it lifts and drops
                // back instead of completing the pass.
                if (holdPosition && holdLeader != null && r.IsPlayer &&
                    r != holdLeader)
                {
                    float gap = holdLeader.Distance - r.Distance;
                    float cap = gap < 8.5f
                        ? holdLeader.SpeedKmh - 20f
                        : holdLeader.SpeedKmh +
                          Mathf.Clamp((gap - 9f) * 2f, -10f, 35f);
                    r.TargetSpeedKmh = Mathf.Min(r.TargetSpeedKmh,
                        Mathf.Max(0f, cap));
                }

                // SWAP: once the trailer has a clear lane (or is still far
                // back), guarantee the speed to complete the move.
                if (swapTrailer)
                {
                    float gap = swapLeader.Distance - r.Distance;
                    if (gap > -2f && gap < 80f &&
                        (Mathf.Abs(r.Lateral - swapLeader.Lateral) >= LateralClearance ||
                         gap > 16f))
                    {
                        r.TargetSpeedKmh = Mathf.Max(r.TargetSpeedKmh,
                            Mathf.Min(swapLeader.TargetSpeedKmh + 22f,
                                      swapLeader.SpeedKmh + 26f));
                    }
                }
            }
        }

        // A lateral move may never carry a car into the side of a car it
        // is longitudinally alongside: outside the clearance zone it is
        // clamped at the zone edge, inside the zone it may only move
        // away. Lane changes behind a car (gap > 7.2 m) are unrestricted.
        private float GuardLateralMove(Racer r, float prevLat, float newLat)
        {
            foreach (Racer o in racers)
            {
                if (o == r) continue;
                if (Mathf.Abs(GapAhead(r, o)) >= 7.2f) continue;
                float prevDiff = prevLat - o.Lateral;
                if (prevDiff >= 2.35f)
                    newLat = Mathf.Max(newLat, o.Lateral + 2.35f);
                else if (prevDiff <= -2.35f)
                    newLat = Mathf.Min(newLat, o.Lateral - 2.35f);
                else if (Mathf.Abs(newLat - o.Lateral) < Mathf.Abs(prevDiff))
                    newLat = prevLat;
            }
            return newLat;
        }

        // Hard guarantee: same-lane pairs (lateral < 2.2 m) keep at least
        // 6.5 m centre-to-centre. Only the following car is ever moved
        // (backwards, by the exact shortfall) and its speed is matched to
        // the leader, so corrections stay small and never shove a leader
        // forward. Iterated front-to-back by progress so a chain of cars
        // compressing into a corner resolves in one frame.
        private void ResolveSeparation(float dt)
        {
            // HOLD order guarantee: trailer's nose never gets ahead.
            if (holdPosition && holdLeader != null)
            {
                Racer trailer = OtherPlayer(holdLeader);
                if (trailer.Distance > holdLeader.Distance - 1f)
                {
                    trailer.Distance = holdLeader.Distance - 1f;
                    trailer.SpeedKmh = Mathf.Min(trailer.SpeedKmh,
                        holdLeader.SpeedKmh);
                }
            }

            List<Racer> sorted = new List<Racer>(racers);
            sorted.Sort((x, y) => y.Distance.CompareTo(x.Distance));
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    Racer back = sorted[i];
                    for (int j = 0; j < sorted.Count; j++)
                    {
                        if (i == j) continue;
                        Racer front = sorted[j];
                        float gap = GapAhead(back, front);
                        if (gap >= MinLongGap || gap < 0f) continue;
                        if (gap == 0f && i < j) continue; // exact tie: one side only
                        float latDiff = Mathf.Abs(back.Lateral - front.Lateral);
                        if (latDiff >= LateralClearance) continue;
                        back.Distance -= MinLongGap - gap;
                        back.SpeedKmh = Mathf.Min(back.SpeedKmh, front.SpeedKmh);
                        back.TargetSpeedKmh = Mathf.Min(back.TargetSpeedKmh,
                            front.SpeedKmh + 5f);
                        // Nudge sideways out of the lane, gently, so the
                        // pair can separate instead of queueing forever.
                        float dir = back.Lateral >= front.Lateral ? 1f : -1f;
                        back.Lateral = Mathf.Clamp(
                            back.Lateral + dir * 1.2f * dt,
                            -TrackLateralLimit, TrackLateralLimit);
                    }
                }
            }
        }

        // The two player cars are always the selected team's pair, in
        // grid order: driver 0 first, then driver 1.
        private Racer PlayerA()
        {
            return racers[selectedTeam * 2];
        }

        private Racer PlayerB()
        {
            return racers[selectedTeam * 2 + 1];
        }

        private Racer OtherPlayer(Racer r)
        {
            return r == PlayerA() ? PlayerB() : PlayerA();
        }

        // Camera/HUD hero: whichever player car is currently ahead.
        private Racer Hero()
        {
            return PlayerA().Distance >= PlayerB().Distance
                ? PlayerA() : PlayerB();
        }

        private void ApplySelection()
        {
            for (int i = 0; i < racers.Count; i++)
            {
                racers[i].IsPlayer = i / 2 == selectedTeam;
                racers[i].IsHero = racers[i].IsPlayer && i % 2 == 0;
            }
            // Pit-wall accent strips take the selected livery colour.
            Color accent = Color.Lerp(TeamColors[selectedTeam],
                Color.white, 0.12f);
            accent.a = 0.75f;
            foreach (Image strip in accentStrips)
                if (strip != null) strip.color = accent;
        }

        private void SelectTeam(int team)
        {
            selectedTeam = Mathf.Clamp(team, 0, TeamNames.Length - 1);
            ApplySelection();
            RefreshTeamRows();
            // Preview camera jumps to the new car on the next frame
            // (same orbit angle), so the tap has instant feedback.
        }

        // Clean, repeatable reset to the staggered grid. BasePace is
        // kept from creation so restarts do not reshuffle team strength.
        private void ResetRace()
        {
            for (int i = 0; i < racers.Count; i++)
            {
                Racer r = racers[i];
                r.Distance = -i * 9f;
                r.SpeedKmh = 0f;
                r.TargetSpeedKmh = 0f;
                r.PrevSpeed = 0f;
                r.TyreWear = Random.Range(0f, 4f);
                r.Lateral = i % 2 == 0 ? -2.35f : 2.35f;
                r.LateralTarget = r.Lateral;
                r.LateralRate = 1.5f;
                r.PitTimer = 0f;
                r.PitStops = 0;
                r.Position = i + 1;
                r.WheelAngle = 0f;
                r.AlongsideTimer = 0f;
            }
            paceMode = PaceMode.Balanced;
            holdPosition = false;
            holdLeader = null;
            swapRequested = false;
            swapLeader = null;
            raceTime = 0f;
            hudTimer = 0f;
            radioTimer = 0f;
            raceFinished = false;
            broadcastInit = false;
            if (menuButtonText != null) menuButtonText.text = "MENU";
            UpdateCarTransforms(0f);
        }

        private void EnterMenu()
        {
            raceStarted = false;
            ResetRace();
            ApplySelection();
            RefreshTeamRows();
            if (menuRoot != null) menuRoot.SetActive(true);
            SetRaceHudVisible(false);
            if (rotateRt != null) rotateRt.gameObject.SetActive(false);
            if (speedOverlay != null)
                speedOverlay.color = new Color(1f, 1f, 1f, 0f);
            UpdateMenuCamera(0f);
        }

        private void StartRace()
        {
            ApplySelection();
            EnsureDetailedHero();
            ResetRace();
            raceStarted = true;
            if (menuRoot != null) menuRoot.SetActive(false);
            SetRaceHudVisible(true);
            if (rotateRt != null)
                rotateRt.gameObject.SetActive(layoutInit && layoutPortrait);
            if (cameraMode == CameraMode.Chase) SnapChaseCamera();
            UpdateHud();
            SetRadio("Engineer: Green light, " + PlayerA().Code +
                     " and " + PlayerB().Code + ". Push now.");
        }

        private void CheckFinish()
        {
            if (raceFinished || track == null) return;
            Racer leader = racers[0];
            foreach (Racer r in racers)
                if (r.Distance > leader.Distance) leader = r;
            if (leader.Distance < TotalLaps * track.Length) return;
            raceFinished = true;
            if (menuButtonText != null) menuButtonText.text = "CHANGE TEAM";
            SetRadio("Chequered flag - " + leader.Code +
                     " wins. Tap CHANGE TEAM for a new race.");
        }

        private void SetRaceHudVisible(bool visible)
        {
            foreach (GameObject go in raceHudObjects)
                if (go != null) go.SetActive(visible);
        }

        // Only one car is built at full detail (iPhone WebGL budget).
        // Move that detail to the selected team's lead car at race
        // start, once, rather than on every menu tap.
        private void EnsureDetailedHero()
        {
            Racer hero = PlayerA();
            if (detailedRacer == hero) return;
            if (detailedRacer != null) RebuildCar(detailedRacer, false);
            RebuildCar(hero, true);
            detailedRacer = hero;
        }

        private void RebuildCar(Racer r, bool detailed)
        {
            Transform oldRoot = r.Root;
            Transform[] wheels;
            GameObject car = CarFactory.CreateCar(r.Livery, detailed,
                out wheels);
            car.name = r.Team + " " + r.Code;
            car.transform.SetParent(transform, false);
            if (oldRoot != null)
            {
                car.transform.position = oldRoot.position;
                car.transform.rotation = oldRoot.rotation;
            }
            r.Root = car.transform;
            r.Wheels = wheels;
            // Deferred destroy: old and new share a livery and a spot
            // for one frame, which is invisible in practice. Shared
            // cached materials / primitive meshes are never destroyed.
            if (oldRoot != null) Object.Destroy(oldRoot.gameObject);
        }

        // Slow orbit around the selected team's lead car on the grid.
        // Height clears neighbouring cars; radius stays inside the
        // catch fence. In landscape the view is yawed so the car sits
        // right of the team panel instead of behind it.
        private void UpdateMenuCamera(float dt)
        {
            if (cam == null || racers.Count == 0) return;
            Racer preview = PlayerA();
            menuOrbit += dt * 0.32f;
            Vector3 carPos = preview.Root.position;
            Vector3 fwd = preview.Root.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 side = new Vector3(fwd.z, 0f, -fwd.x);
            bool portrait = Screen.height > Screen.width;
            float radius = portrait ? 11.8f : 10.6f;
            float height = portrait ? 3.6f : 2.7f;
            cam.transform.position = carPos +
                fwd * (Mathf.Cos(menuOrbit) * radius) +
                side * (Mathf.Sin(menuOrbit) * radius) +
                Vector3.up * height;
            cam.transform.LookAt(carPos + Vector3.up * 0.55f);
            if (portrait)
                // Pitch down: car rises into the band above the grid.
                cam.transform.Rotate(11f, 0f, 0f, Space.Self);
            else
                cam.transform.Rotate(0f, -16f, 0f, Space.Self);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView,
                portrait ? 74f : 54f, dt > 0f ? dt * 3f : 1f);
            broadcastInit = false;
        }

        private void SnapChaseCamera()
        {
            Racer hero = Hero();
            Vector3 heroPos = hero.Root.position;
            Vector3 fwd = hero.Root.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 side = new Vector3(fwd.z, 0f, -fwd.x);
            bool portrait = Screen.height > Screen.width;
            cam.transform.position = heroPos -
                fwd * (portrait ? 11.4f : 8.0f) +
                side * (portrait ? 0f : 0.65f) +
                Vector3.up * (portrait ? 2.95f : 1.95f);
            cam.transform.LookAt(heroPos + fwd * 16f + Vector3.up * 1.1f);
            cam.fieldOfView = portrait ? 80f : 62f;
        }

        private void UpdateCarTransforms(float dt)
        {
            foreach (Racer r in racers)
            {
                Vector3 pos;
                Vector3 tangent;
                track.Sample(r.Distance, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                // Body language, clamped hard: pitch under accel/braking,
                // roll and a slight yaw slip through corners. The old
                // 2.2-degree pitch dropped the front wing (z=3.18) by
                // ~12 cm, straight through the asphalt.
                float accel = dt > 0.0001f ? (r.SpeedKmh - r.PrevSpeed) / dt : 0f;
                r.PrevSpeed = r.SpeedKmh;
                float curvature = track.CurvatureAhead(r.Distance + 18f);
                Vector3 aheadPos;
                Vector3 aheadTangent;
                track.Sample(r.Distance + 30f, out aheadPos, out aheadTangent);
                float turnSign = Mathf.Sign(Vector3.Cross(tangent, aheadTangent).y);
                float speed01 = Mathf.Clamp01(r.SpeedKmh / 320f);
                float pitch = Mathf.Clamp(-accel * 0.006f, -0.65f, 0.85f);
                float roll = Mathf.Clamp(
                    turnSign * Mathf.Clamp01(curvature * 2.2f) * 1.5f * speed01,
                    -1.5f, 1.5f);
                float yawSlip = Mathf.Clamp(turnSign * curvature * 1.2f, -1.2f, 1.2f);
                // Bounce only ever lifts, never digs in.
                float bob = (0.5f + 0.5f * Mathf.Sin(
                    r.Distance * 0.55f + r.Position * 2.1f)) * 0.006f * speed01;
                // Ride height: tyre bottom sits 0.01 m below the car root,
                // asphalt top is at 0.03 m, racing-line ribbon at 0.038 m.
                // Base height clears both, plus exact compensation for the
                // axle drop pitch/roll would otherwise cause, so floor,
                // wings and tyres never go below the asphalt.
                float pitchDrop = Mathf.Sin(Mathf.Abs(pitch) * Mathf.Deg2Rad) * 1.85f;
                float rollDrop = Mathf.Sin(Mathf.Abs(roll) * Mathf.Deg2Rad) * 0.95f;
                float ride = AsphaltHeight + 0.018f + pitchDrop + rollDrop + bob;
                float lateral = Mathf.Clamp(r.Lateral,
                    -TrackLateralLimit, TrackLateralLimit);
                r.Root.position = new Vector3(
                    pos.x + side.x * lateral,
                    Mathf.Max(pos.y, 0f) + ride,
                    pos.z + side.z * lateral);
                if (tangent.sqrMagnitude > 0.001f)
                {
                    Quaternion heading = Quaternion.LookRotation(tangent, Vector3.up);
                    r.Root.rotation = heading *
                        Quaternion.Euler(pitch, yawSlip, roll);
                }

                r.WheelAngle += r.SpeedKmh / 3.6f / 0.38f * Mathf.Rad2Deg * dt;
                float steer = turnSign * Mathf.Clamp01(curvature * 2.4f) * 17f;
                for (int i = 0; i < r.Wheels.Length; i++)
                {
                    float yaw = i < 2 ? steer : 0f;
                    r.Wheels[i].localRotation =
                        Quaternion.Euler(0f, yaw, 0f) *
                        Quaternion.Euler(r.WheelAngle, 0f, 0f);
                }
            }
        }

        private void UpdateCamera(float dt)
        {
            Racer hero = Hero();
            Vector3 heroPos = hero.Root.position;
            Vector3 forward = hero.Root.forward;
            forward.y = 0f;
            forward.Normalize();
            float speed01 = Mathf.Clamp01(hero.SpeedKmh / 320f);
            float curvature = track.CurvatureAhead(hero.Distance + 25f);

            if (cameraMode == CameraMode.Chase)
            {
                // Low, close chase like the reference footage / F1 26:
                // car fills the lower frame, track rushes past the edges.
                // Pulls back and rises a touch at top speed, banks gently
                // into corners.
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                bool portraitCam = Screen.height > Screen.width;
                // Portrait: pull back, rise and widen FOV so the car is
                // not cropped by the narrow frame; centre it (no offset).
                float back = 8.0f + speed01 * 1.8f + (portraitCam ? 3.4f : 0f);
                float height = 1.95f + speed01 * 0.5f + (portraitCam ? 1.0f : 0f);
                Vector3 desired = heroPos - forward * back +
                                  side * (portraitCam ? 0f : 0.65f) +
                                  Vector3.up * height;
                cam.transform.position = Vector3.Lerp(
                    cam.transform.position, desired, 1f - Mathf.Exp(-9f * dt));
                // Landscape: look further/higher ahead so the car sits in
                // the lower third, like a broadcast chase shot.
                Vector3 look = heroPos + forward * (portraitCam
                                   ? 15f + speed01 * 5f
                                   : 16f + speed01 * 6f) +
                               Vector3.up * (portraitCam ? 0.9f : 1.15f);
                look += Vector3.up * Mathf.Sin(Time.time * 29f) * 0.035f * speed01;
                look += side * Mathf.Sin(Time.time * 23f) * 0.024f * speed01;
                cam.transform.LookAt(look);
                float bank = Mathf.Clamp01(curvature * 2.0f) * 2.2f;
                cam.transform.Rotate(0f, 0f, bank * (hero.Lateral >= 0f ? 1f : -1f),
                    Space.Self);
                float targetFov = portraitCam
                    ? Mathf.Min(92f, 80f + speed01 * 14f)
                    : 62f + speed01 * 20f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, dt * 3f);
                broadcastInit = false;
            }
            else if (cameraMode == CameraMode.Onboard)
            {
                // T-cam style: just above the airbox, halo in frame edges.
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                cam.transform.position = heroPos + forward * -0.75f +
                    side * 0.06f + Vector3.up * 1.48f +
                    Vector3.up * Mathf.Sin(Time.time * 41f) * 0.008f * speed01;
                cam.transform.LookAt(heroPos + forward * 42f + Vector3.up * 0.85f);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView,
                    (Screen.height > Screen.width ? 84f : 72f) + speed01 * 12f, dt * 3f);
                broadcastInit = false;
            }
            else if (cameraMode == CameraMode.Helicopter)
            {
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                Vector3 desired = heroPos - forward * 46f + side * 30f +
                                  Vector3.up * 34f;
                cam.transform.position = Vector3.Lerp(
                    cam.transform.position, desired, 1f - Mathf.Exp(-2.2f * dt));
                cam.transform.LookAt(heroPos + forward * 18f);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 38f, dt * 3f);
                broadcastInit = false;
            }
            else
            {
                // Broadcast: fixed trackside cameras, smooth telephoto pan.
                Vector3[] spots = track.BroadcastSpots;
                Vector3 best = spots[0];
                float bestDist = float.MaxValue;
                foreach (Vector3 s in spots)
                {
                    float d = Vector3.Distance(s, heroPos);
                    if (d < bestDist) { bestDist = d; best = s; }
                }
                if (!broadcastInit || cam.transform.position != best)
                {
                    cam.transform.position = best;
                    broadcastLook = heroPos + Vector3.up * 0.8f;
                    broadcastInit = true;
                }
                Vector3 targetLook = heroPos + hero.Root.forward * 4f +
                                     Vector3.up * 0.8f;
                broadcastLook = Vector3.Lerp(broadcastLook, targetLook,
                    1f - Mathf.Exp(-7f * dt));
                cam.transform.LookAt(broadcastLook);
                float dist = Vector3.Distance(best, heroPos);
                float fov = Mathf.Clamp(2400f / Mathf.Max(30f, dist), 17f, 36f);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, dt * 3f);
            }
            ClampCamera(heroPos, forward);
        }

        // Camera collision/height guard, applied after every mode has
        // placed the camera (including lerps between modes): never below
        // a safe height over the asphalt, never outside the catch fence
        // (lateral +/-14.5 m, top ~5.25 m) while below its top, and never
        // inside the hero car. Broadcast spots already sit at 6.5-9 m.
        private void ClampCamera(Vector3 heroPos, Vector3 forward)
        {
            Vector3 p = cam.transform.position;
            Vector3 before = p;
            float minY = cameraMode == CameraMode.Onboard ? 1.18f
                : cameraMode == CameraMode.Broadcast ? 6.0f
                : cameraMode == CameraMode.Helicopter ? 8.0f : 1.25f;
            p.y = Mathf.Max(p.y, minY);
            if (p.y < 6.0f && cameraMode != CameraMode.Onboard)
            {
                Vector3 centre;
                Vector3 tangent;
                track.Sample(Hero().Distance, out centre, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                float lat = Vector3.Dot(p - centre, side);
                float clamped = Mathf.Clamp(lat, -11.5f, 11.5f);
                p += side * (clamped - lat);
                Vector3 toCam = p - heroPos;
                toCam.y = 0f;
                float dist = toCam.magnitude;
                if (dist > 0.001f && dist < 3.4f)
                {
                    Vector3 pushed = heroPos + toCam / dist * 3.4f;
                    p.x = pushed.x;
                    p.z = pushed.z;
                }
            }
            cam.transform.position = p;
            if ((p - before).sqrMagnitude > 0.0001f &&
                cameraMode != CameraMode.Onboard)
            {
                // Re-aim after a real correction (bank roll is dropped
                // for that frame rather than clipping through scenery).
                cam.transform.LookAt(cameraMode == CameraMode.Broadcast
                    ? broadcastLook
                    : heroPos + forward * 12f + Vector3.up * 1.0f);
            }
        }

        // Portrait/landscape adaptation without forcing orientation.
        // Only touches the scaler when the size actually changed, so there
        // is no per-frame resize work or allocation.
        private void AdaptHudToScreen()
        {
            if (hudScaler == null) return;
            int w = Screen.width;
            int h = Screen.height;
            if (w == lastScreenWidth && h == lastScreenHeight) return;
            lastScreenWidth = w;
            lastScreenHeight = h;
            float aspect = h > 0 ? w / (float)h : 1.78f;
            bool portrait = aspect < 1.05f;
            // Reference resolution matches the orientation so panels are
            // laid out in a frame shaped like the phone. Landscape uses a
            // smaller reference than before (1200x675, was 1280x720) so
            // the whole HUD renders larger on a phone held sideways.
            Vector2 reference = portrait
                ? new Vector2(720f, 1280f)
                : new Vector2(1200f, 675f);
            hudScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            hudScaler.screenMatchMode =
                CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            hudScaler.referenceResolution = reference;
            // Match the dimension that keeps BOTH canvas axes at or above
            // the reference, so edge-anchored panels can never be cropped
            // or overlap on extra-wide / extra-tall phones: wider than the
            // reference aspect -> match height (extra width), narrower ->
            // match width (extra height). The overlay canvas itself
            // always fills the screen; the camera rect is pinned full too.
            float refAspect = reference.x / reference.y;
            hudScaler.matchWidthOrHeight = aspect >= refAspect ? 1f : 0f;
            if (cam != null) cam.rect = new Rect(0f, 0f, 1f, 1f);
            if (rotateRt != null)
                rotateRt.gameObject.SetActive(portrait && raceStarted);
            if (fullscreenText != null)
                fullscreenText.text = Screen.fullScreen ? "EXIT FULL" : "FULLSCREEN";
            if (!layoutInit || portrait != layoutPortrait)
            {
                layoutInit = true;
                layoutPortrait = portrait;
                LayoutHud(portrait);
                LayoutMenu(portrait);
            }
        }

        // Compact HUD that fits inside the reference frame in both
        // orientations. Portrait frame is 720x1280, landscape 1200x675;
        // every panel below is anchored to an edge with a margin, and the
        // scaler match rule above guarantees the canvas is never smaller
        // than the reference on either axis.
        private static void SetRect(RectTransform rt, Vector2 anchor,
            Vector2 anchoredPos, Vector2 size)
        {
            if (rt == null) return;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
        }

        private void LayoutHud(bool portrait)
        {
            if (towerRt == null) return;
            if (rotateRt != null)
            {
                rotateRt.gameObject.SetActive(portrait && raceStarted);
                if (portrait)
                    SetRect(rotateRt, new Vector2(0.5f, 0.5f),
                        new Vector2(0f, -215f), new Vector2(640f, 104f));
            }
            if (portrait)
            {
                // Leaderboard top-left, fullscreen + sector top-right.
                SetRect(towerRt, new Vector2(0f, 1f),
                    new Vector2(12f, -12f), new Vector2(300f, 380f));
                if (timingText != null) timingText.fontSize = 20;
                SetRect(fullscreenRt, new Vector2(1f, 1f),
                    new Vector2(-12f, -12f), new Vector2(200f, 56f));
                if (fullscreenText != null) fullscreenText.fontSize = 21;
                SetRect(sectorRt, new Vector2(1f, 1f),
                    new Vector2(-12f, -80f), new Vector2(250f, 54f));
                if (sectorText != null) sectorText.fontSize = 25;
                SetRect(menuButtonRt, new Vector2(1f, 1f),
                    new Vector2(-12f, -146f), new Vector2(200f, 50f));
                if (menuButtonText != null) menuButtonText.fontSize = 20;
                // Radio full-width under the tower, wraps to two lines.
                SetRect(radioRt, new Vector2(0f, 1f),
                    new Vector2(12f, -404f), new Vector2(696f, 64f));
                if (radioText != null) radioText.fontSize = 19;
                // Minimap bottom-left, gear/speed bottom-right, both
                // above the mode line and the two-row order buttons.
                SetRect(mapRt, new Vector2(0f, 0f),
                    new Vector2(12f, 196f), new Vector2(300f, 118f));
                SetRect(heroRt, new Vector2(1f, 0f),
                    new Vector2(-12f, 196f), new Vector2(330f, 118f));
                if (heroText != null) heroText.fontSize = 34;
                SetRect(modeRt, new Vector2(0.5f, 0f),
                    new Vector2(0f, 144f), new Vector2(696f, 40f));
                if (modeText != null) modeText.fontSize = 18;
                // Order buttons: 4 + 3 rows, fully inside the width.
                SetRect(barRt, new Vector2(0.5f, 0f),
                    new Vector2(0f, 12f), new Vector2(696f, 116f));
                if (orderGrid != null)
                {
                    orderGrid.constraintCount = 4;
                    orderGrid.cellSize = new Vector2(168f, 54f);
                }
                foreach (Text t in orderButtonTexts) t.fontSize = 20;
            }
            else
            {
                // Landscape frame is 1200x675; panels/fonts are larger
                // than the old 1280x720 layout so text and touch targets
                // stay readable on a phone.
                SetRect(towerRt, new Vector2(0f, 1f),
                    new Vector2(14f, -14f), new Vector2(228f, 368f));
                if (timingText != null) timingText.fontSize = 19;
                SetRect(fullscreenRt, new Vector2(1f, 1f),
                    new Vector2(-14f, -14f), new Vector2(204f, 58f));
                if (fullscreenText != null) fullscreenText.fontSize = 21;
                SetRect(sectorRt, new Vector2(1f, 1f),
                    new Vector2(-14f, -84f), new Vector2(228f, 58f));
                if (sectorText != null) sectorText.fontSize = 26;
                SetRect(menuButtonRt, new Vector2(1f, 1f),
                    new Vector2(-14f, -152f), new Vector2(204f, 50f));
                if (menuButtonText != null) menuButtonText.fontSize = 20;
                SetRect(radioRt, new Vector2(0.5f, 1f),
                    new Vector2(0f, -14f), new Vector2(520f, 50f));
                if (radioText != null) radioText.fontSize = 19;
                SetRect(mapRt, new Vector2(0f, 0f),
                    new Vector2(14f, 14f), new Vector2(200f, 152f));
                SetRect(heroRt, new Vector2(1f, 0f),
                    new Vector2(-14f, 14f), new Vector2(282f, 140f));
                if (heroText != null) heroText.fontSize = 40;
                SetRect(modeRt, new Vector2(0.5f, 0f),
                    new Vector2(0f, 92f), new Vector2(620f, 36f));
                if (modeText != null) modeText.fontSize = 18;
                // One row of 7, clear of minimap (ends x=214) and the
                // speed block (starts x=904) in the 1200-wide frame.
                SetRect(barRt, new Vector2(0.5f, 0f),
                    new Vector2(0f, 14f), new Vector2(600f, 64f));
                if (orderGrid != null)
                {
                    orderGrid.constraintCount = 7;
                    orderGrid.cellSize = new Vector2(78f, 56f);
                }
                foreach (Text t in orderButtonTexts) t.fontSize = 14;
            }
        }

        private void ToggleFullscreen()
        {
            bool wasFullscreen = Screen.fullScreen;
            try
            {
                Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
                Screen.fullScreen = !wasFullscreen;
            }
            catch (System.Exception)
            {
                ShowFullscreenHint();
                return;
            }
            // The toggle can apply asynchronously (or silently no-op on
            // iPhone, which has no element fullscreen API in Safari), so
            // verify after a short delay instead of trusting the set.
            StartCoroutine(CheckFullscreen(wasFullscreen));
        }

        private IEnumerator CheckFullscreen(bool wasFullscreen)
        {
            yield return new WaitForSecondsRealtime(0.6f);
            if (Screen.fullScreen == wasFullscreen)
            {
                ShowFullscreenHint();
            }
            else
            {
                SetRadio(Screen.fullScreen
                    ? "Fullscreen on. Rotate to landscape for the full view."
                    : "Fullscreen off.");
            }
        }

        private void ShowFullscreenHint()
        {
            SetRadio("iPhone blocks fullscreen here. Tap Copy link below " +
                     "the player, open it in Safari, then rotate to landscape.");
        }

        // ---------------- HUD ----------------

        private Font UiFont()
        {
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return f;
        }

        private void BuildHud()
        {
            GameObject canvasGo = new GameObject("Pit Wall Canvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hudScaler = canvasGo.AddComponent<CanvasScaler>();
            hudScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            hudScaler.referenceResolution = new Vector2(1200f, 675f);
            hudScaler.matchWidthOrHeight = 0.5f;
            lastScreenWidth = 0;
            lastScreenHeight = 0;

            // Broadcast vignette + speed-edge overlay (behind the panels).
            GameObject vigGo = new GameObject("Vignette");
            vigGo.transform.SetParent(canvasGo.transform, false);
            RawImage vignette = vigGo.AddComponent<RawImage>();
            vignette.texture = VignetteTexture();
            vignette.raycastTarget = false;
            Stretch(vignette.rectTransform, 0f);

            GameObject speedGo = new GameObject("Speed Overlay");
            speedGo.transform.SetParent(canvasGo.transform, false);
            speedOverlay = speedGo.AddComponent<Image>();
            speedOverlay.sprite = SpeedLinesSprite();
            speedOverlay.color = new Color(1f, 1f, 1f, 0f);
            speedOverlay.raycastTarget = false;
            Stretch(speedOverlay.rectTransform, 0f);

            // Warm sun glare, positioned on the sun each frame.
            GameObject glareGo = new GameObject("Sun Glare");
            glareGo.transform.SetParent(canvasGo.transform, false);
            sunGlare = glareGo.AddComponent<RawImage>();
            sunGlare.texture = GlareTexture();
            sunGlare.color = new Color(1f, 0.86f, 0.66f, 0f);
            sunGlare.raycastTarget = false;
            RectTransform glareRt = sunGlare.rectTransform;
            glareRt.anchorMin = new Vector2(0.5f, 0.5f);
            glareRt.anchorMax = new Vector2(0.5f, 0.5f);
            glareRt.pivot = new Vector2(0.5f, 0.5f);
            glareRt.sizeDelta = new Vector2(760f, 760f);
            canvasGo.AddComponent<GraphicRaycaster>();
            if (FindObjectOfType<EventSystem>() == null)
            {
                GameObject eventGo = new GameObject("EventSystem");
                eventGo.AddComponent<EventSystem>();
                eventGo.AddComponent<StandaloneInputModule>();
            }

            // Timing tower (left).
            GameObject tower = Panel(canvasGo.transform, new Vector2(0f, 1f),
                new Vector2(14f, -14f), new Vector2(215f, 372f));
            towerRt = tower.GetComponent<RectTransform>();
            raceHudObjects.Add(tower);
            timingText = Label(tower.transform, "", 17, TextAnchor.UpperLeft);
            Stretch(timingText.rectTransform, 10f);

            // Hero / speed block (bottom right, like the reference video).
            GameObject heroPanel = Panel(canvasGo.transform, new Vector2(1f, 0f),
                new Vector2(-14f, 14f), new Vector2(282f, 132f));
            heroRt = heroPanel.GetComponent<RectTransform>();
            raceHudObjects.Add(heroPanel);
            heroText = Label(heroPanel.transform, "", 38, TextAnchor.MiddleRight);
            Stretch(heroText.rectTransform, 10f);
            // RPM bar + DRS indicator under the speed readout.
            GameObject rpmBg = new GameObject("RPM Background");
            rpmBg.transform.SetParent(heroPanel.transform, false);
            RectTransform rpmBgRt = rpmBg.AddComponent<RectTransform>();
            rpmBgRt.anchorMin = new Vector2(0f, 0f);
            rpmBgRt.anchorMax = new Vector2(1f, 0f);
            rpmBgRt.pivot = new Vector2(0.5f, 0f);
            rpmBgRt.anchoredPosition = new Vector2(0f, 26f);
            rpmBgRt.sizeDelta = new Vector2(-20f, 10f);
            Image rpmBgImg = rpmBg.AddComponent<Image>();
            rpmBgImg.color = new Color(1f, 1f, 1f, 0.16f);
            rpmBgImg.raycastTarget = false;
            GameObject rpmGo = new GameObject("RPM Fill");
            rpmGo.transform.SetParent(rpmBg.transform, false);
            RectTransform rpmRt = rpmGo.AddComponent<RectTransform>();
            rpmRt.anchorMin = Vector2.zero;
            rpmRt.anchorMax = Vector2.one;
            rpmRt.offsetMin = Vector2.zero;
            rpmRt.offsetMax = Vector2.zero;
            rpmFill = rpmGo.AddComponent<Image>();
            rpmFill.color = new Color(0.15f, 0.85f, 0.35f, 0.95f);
            rpmFill.raycastTarget = false;
            drsText = Label(heroPanel.transform, "", 17, TextAnchor.LowerRight);
            RectTransform drsRt = drsText.rectTransform;
            drsRt.anchorMin = new Vector2(0f, 0f);
            drsRt.anchorMax = new Vector2(1f, 0f);
            drsRt.pivot = new Vector2(0.5f, 0f);
            drsRt.anchoredPosition = new Vector2(-10f, 2f);
            drsRt.sizeDelta = new Vector2(-20f, 22f);

            // Minimap (bottom left).
            GameObject mapPanel = Panel(canvasGo.transform, new Vector2(0f, 0f),
                new Vector2(14f, 96f), new Vector2(190f, 150f));
            mapRt = mapPanel.GetComponent<RectTransform>();
            raceHudObjects.Add(mapPanel);
            // Bare outline minimap like the reference: near-transparent panel.
            mapPanel.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.09f, 0.18f);
            GameObject mapGo = new GameObject("Minimap");
            mapGo.transform.SetParent(mapPanel.transform, false);
            minimap = mapGo.AddComponent<RawImage>();
            Stretch(minimap.rectTransform, 6f);
            BuildMinimapBase();

            // Sector time (top right, under the fullscreen button).
            GameObject sectorPanel = Panel(canvasGo.transform, new Vector2(1f, 1f),
                new Vector2(-14f, -72f), new Vector2(210f, 54f));
            sectorRt = sectorPanel.GetComponent<RectTransform>();
            raceHudObjects.Add(sectorPanel);
            sectorText = Label(sectorPanel.transform, "", 24, TextAnchor.MiddleCenter);
            sectorText.fontStyle = FontStyle.Bold;
            Stretch(sectorText.rectTransform, 6f);

            // Radio line (top centre).
            GameObject radioPanel = Panel(canvasGo.transform, new Vector2(0.5f, 1f),
                new Vector2(0f, -14f), new Vector2(560f, 44f));
            radioRt = radioPanel.GetComponent<RectTransform>();
            raceHudObjects.Add(radioPanel);
            radioText = Label(radioPanel.transform, "", 18, TextAnchor.MiddleCenter);
            radioText.horizontalOverflow = HorizontalWrapMode.Wrap;
            Stretch(radioText.rectTransform, 8f);

            // Order buttons (bottom centre).
            GameObject bar = new GameObject("Order Bar");
            bar.transform.SetParent(canvasGo.transform, false);
            barRt = bar.AddComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 0f);
            barRt.anchorMax = new Vector2(0.5f, 0f);
            barRt.pivot = new Vector2(0.5f, 0f);
            barRt.anchoredPosition = new Vector2(0f, 14f);
            barRt.sizeDelta = new Vector2(760f, 62f);
            raceHudObjects.Add(bar);
            GridLayoutGroup layout = bar.AddComponent<GridLayoutGroup>();
            orderGrid = layout;
            layout.cellSize = new Vector2(102f, 54f);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 7;
            layout.spacing = new Vector2(8f, 8f);
            layout.childAlignment = TextAnchor.MiddleCenter;

            AddButton(bar.transform, "ATTACK", () =>
            {
                paceMode = PaceMode.Attack;
                SetRadio("Engineer: Copy, full attack. Watch the tyre temps.");
            });
            AddButton(bar.transform, "BALANCE", () =>
            {
                paceMode = PaceMode.Balanced;
                SetRadio("Engineer: Balance mode, hold the rhythm.");
            });
            AddButton(bar.transform, "SAVE TYRE", () =>
            {
                paceMode = PaceMode.SaveTyres;
                SetRadio("Engineer: Save tyres, manage to the pit window.");
            });
            AddButton(bar.transform, "PIT", PitPlayerCar);
            AddButton(bar.transform, "SWAP", () =>
            {
                swapRequested = true;
                swapLeader = Hero();
                holdPosition = false;
                holdLeader = null;
                SetRadio("Engineer: Team order, swap positions, no fighting.");
            });
            AddButton(bar.transform, "HOLD", () =>
            {
                holdPosition = !holdPosition;
                holdLeader = holdPosition ? Hero() : null;
                swapRequested = false;
                swapLeader = null;
                SetRadio(holdPosition
                    ? "Engineer: Hold position, do not attack each other."
                    : "Engineer: Free to race each other now.");
            });
            AddButton(bar.transform, "CAMERA", () =>
            {
                cameraMode = (CameraMode)(((int)cameraMode + 1) % 4);
                SetRadio("Camera: " + CameraName());
            });

            // Fullscreen toggle (top right, user-gesture driven, guarded).
            GameObject fsGo = new GameObject("Fullscreen Button");
            fsGo.transform.SetParent(canvasGo.transform, false);
            RectTransform fsRt = fsGo.AddComponent<RectTransform>();
            fullscreenRt = fsRt;
            fsRt.anchorMin = new Vector2(1f, 1f);
            fsRt.anchorMax = new Vector2(1f, 1f);
            fsRt.pivot = new Vector2(1f, 1f);
            fsRt.anchoredPosition = new Vector2(-14f, -14f);
            fsRt.sizeDelta = new Vector2(176f, 48f);
            Image fsImg = fsGo.AddComponent<Image>();
            // Same red as the order buttons so it is impossible to miss.
            fsImg.color = new Color(0.75f, 0.05f, 0.08f, 0.95f);
            Button fsButton = fsGo.AddComponent<Button>();
            fsButton.targetGraphic = fsImg;
            fsButton.onClick.AddListener(ToggleFullscreen);
            Text fsText = Label(fsGo.transform, "FULLSCREEN", 18, TextAnchor.MiddleCenter);
            fullscreenText = fsText;
            fsText.fontStyle = FontStyle.Bold;
            Stretch(fsText.rectTransform, 2f);

            // MENU button (race only): back to team selection with a
            // full reset. Becomes CHANGE TEAM after the chequered flag.
            GameObject menuBtnGo = new GameObject("Menu Button");
            menuBtnGo.transform.SetParent(canvasGo.transform, false);
            menuButtonRt = menuBtnGo.AddComponent<RectTransform>();
            menuButtonRt.anchorMin = new Vector2(1f, 1f);
            menuButtonRt.anchorMax = new Vector2(1f, 1f);
            menuButtonRt.pivot = new Vector2(1f, 1f);
            menuButtonRt.anchoredPosition = new Vector2(-14f, -152f);
            menuButtonRt.sizeDelta = new Vector2(204f, 50f);
            Image menuBtnImg = menuBtnGo.AddComponent<Image>();
            menuBtnImg.color = new Color(0.04f, 0.05f, 0.08f, 0.90f);
            Button menuBtn = menuBtnGo.AddComponent<Button>();
            menuBtn.targetGraphic = menuBtnImg;
            menuBtn.onClick.AddListener(EnterMenu);
            menuButtonText = Label(menuBtnGo.transform, "MENU", 20,
                TextAnchor.MiddleCenter);
            menuButtonText.fontStyle = FontStyle.Bold;
            Stretch(menuButtonText.rectTransform, 2f);
            raceHudObjects.Add(menuBtnGo);

            // Rotate-to-landscape prompt (portrait only, non-blocking:
            // raycasts pass through so the FULLSCREEN button and order
            // buttons stay tappable underneath it).
            GameObject rotatePanel = Panel(canvasGo.transform, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -215f), new Vector2(640f, 104f));
            rotateRt = rotatePanel.GetComponent<RectTransform>();
            rotatePanel.GetComponent<Image>().color =
                new Color(0.02f, 0.03f, 0.05f, 0.88f);
            rotatePanel.GetComponent<Image>().raycastTarget = false;
            Text rotateText = Label(rotatePanel.transform,
                "<size=27><b>ROTATE TO LANDSCAPE</b></size>\n" +
                "<size=19>Tap FULLSCREEN, then turn your phone sideways.</size>",
                27, TextAnchor.MiddleCenter);
            rotateText.horizontalOverflow = HorizontalWrapMode.Wrap;
            rotateText.lineSpacing = 1.2f;
            Stretch(rotateText.rectTransform, 10f);
            rotatePanel.SetActive(false);

            GameObject modePanel = Panel(canvasGo.transform, new Vector2(0.5f, 0f),
                new Vector2(0f, 84f), new Vector2(460f, 34f));
            modeRt = modePanel.GetComponent<RectTransform>();
            raceHudObjects.Add(modePanel);
            modeText = Label(modePanel.transform, "", 17, TextAnchor.MiddleCenter);
            modeText.horizontalOverflow = HorizontalWrapMode.Wrap;
            Stretch(modeText.rectTransform, 4f);
            BuildMenu(canvasGo.transform);
            if (rotateRt != null) rotateRt.SetAsLastSibling();
            if (fullscreenRt != null) fullscreenRt.SetAsLastSibling();
        }

        private string CameraName()
        {
            if (cameraMode == CameraMode.Chase) return "CHASE";
            if (cameraMode == CameraMode.Broadcast) return "BROADCAST";
            if (cameraMode == CameraMode.Helicopter) return "HELICOPTER";
            return "ONBOARD";
        }

        private void PitPlayerCar()
        {
            Racer target = PlayerA().TyreWear >= PlayerB().TyreWear
                ? PlayerA() : PlayerB();
            if (target.PitTimer > 0f)
            {
                SetRadio("Engineer: " + target.Code + " is already in the pits.");
                return;
            }
            target.PitTimer = 7f;
            target.PitStops++;
            SetRadio("Engineer: " + target.Code + ", box box, pit this lap.");
        }

        private void SetRadio(string message)
        {
            if (radioText != null) radioText.text = message;
            if (!raceStarted && menuInfoText != null)
                menuInfoText.text = message;
            radioTimer = 6f;
        }

        private void UpdateHud()
        {
            List<Racer> sorted = new List<Racer>(racers);
            sorted.Sort((x, y) => y.Distance.CompareTo(x.Distance));
            Racer leader = sorted[0];

            Racer hero = Hero();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("P" + hero.Position + "   LAP " + LapOf(hero) + "/" + TotalLaps);
            for (int i = 0; i < Mathf.Min(12, sorted.Count); i++)
            {
                Racer r = sorted[i];
                string gap = i == 0 ? "LEADER"
                    : "+" + ((leader.Distance - r.Distance) / 78f).ToString("0.000");
                string hex = ColorUtility.ToHtmlStringRGB(r.Livery);
                sb.AppendLine((r.IsPlayer ? "> " : "  ") + (i + 1) +
                              "  <color=#" + hex + ">||</color> " + r.Code +
                              "   " + gap);
            }
            timingText.text = sb.ToString();
            int gear = Mathf.Clamp(1 + Mathf.FloorToInt(hero.SpeedKmh / 42f), 1, 8);
            heroText.text = gear + "    " + Mathf.RoundToInt(hero.SpeedKmh) + " KM/H";
            if (sectorText != null)
            {
                float lapDist = Mathf.Repeat(hero.Distance, track.Length);
                int sector = Mathf.Clamp(
                    Mathf.FloorToInt(lapDist / track.Length * 3f) + 1, 1, 3);
                float sectorDist = lapDist - (sector - 1) * track.Length / 3f;
                float sectorSecs = sectorDist /
                    Mathf.Max(12f, hero.SpeedKmh / 3.6f);
                sectorText.text = "S" + sector + "   0:" +
                    sectorSecs.ToString("00.000");
            }
            UpdateSunGlare();
            if (rpmFill != null)
            {
                float rpm01 = Mathf.Repeat(hero.SpeedKmh / 42f, 1f);
                rpmFill.rectTransform.anchorMax = new Vector2(
                    Mathf.Clamp01(0.25f + rpm01 * 0.75f), 1f);
                rpmFill.color = rpm01 > 0.82f
                    ? new Color(0.92f, 0.16f, 0.18f, 0.95f)
                    : rpm01 > 0.55f
                        ? new Color(0.95f, 0.72f, 0.14f, 0.95f)
                        : new Color(0.15f, 0.85f, 0.35f, 0.95f);
            }
            if (drsText != null)
            {
                Racer ahead = null;
                foreach (Racer r in racers)
                    if (r != hero && r.Distance > hero.Distance &&
                        (ahead == null || r.Distance < ahead.Distance))
                        ahead = r;
                bool drs = ahead != null &&
                           ahead.Distance - hero.Distance < 55f &&
                           hero.SpeedKmh > 200f;
                drsText.text = drs ? "DRS OPEN" : "DRS --";
                drsText.color = drs
                    ? new Color(0.25f, 0.95f, 0.45f)
                    : new Color(1f, 1f, 1f, 0.45f);
            }
            if (speedOverlay != null)
            {
                float a = Mathf.Clamp01((hero.SpeedKmh - 190f) / 130f) * 0.55f;
                speedOverlay.color = new Color(1f, 1f, 1f, a);
            }

            string pace = paceMode == PaceMode.Attack ? "ATTACK"
                : paceMode == PaceMode.SaveTyres ? "SAVE TYRE" : "BALANCE";
            modeText.text = TeamNames[selectedTeam] + " | " + pace +
                (holdPosition ? " | HOLD" : "") +
                " | " + PlayerA().Code + " " +
                Mathf.RoundToInt(PlayerA().TyreWear) + "% " +
                PlayerB().Code + " " +
                Mathf.RoundToInt(PlayerB().TyreWear) + "%" +
                " | " + CameraName();

            DrawMinimap();
        }

        private int LapOf(Racer r)
        {
            return Mathf.Clamp(1 + Mathf.FloorToInt(Mathf.Max(0f, r.Distance) / track.Length),
                1, TotalLaps);
        }

        private void BuildMinimapBase()
        {
            const int w = 190;
            const int h = 150;
            minimapTexture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            minimapBase = new Color32[w * h];
            Color32 bg = new Color32(10, 14, 22, 0);
            for (int i = 0; i < minimapBase.Length; i++) minimapBase[i] = bg;

            Vector2 min;
            Vector2 max;
            track.Bounds(out min, out max);
            foreach (Vector3 p in track.Centerline)
            {
                int x = Mathf.RoundToInt(Mathf.InverseLerp(min.x, max.x, p.x) * (w - 16)) + 8;
                int y = Mathf.RoundToInt(Mathf.InverseLerp(min.y, max.y, p.z) * (h - 16)) + 8;
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    int px = x + dx;
                    int py = y + dy;
                    if (px >= 0 && px < w && py >= 0 && py < h)
                        minimapBase[py * w + px] = new Color32(230, 230, 235, 255);
                }
            }
            minimap.texture = minimapTexture;
        }

        private void DrawMinimap()
        {
            if (minimapTexture == null) return;
            const int w = 190;
            const int h = 150;
            Color32[] pixels = (Color32[])minimapBase.Clone();
            Vector2 min;
            Vector2 max;
            track.Bounds(out min, out max);
            foreach (Racer r in racers)
            {
                Vector3 pos = r.Root.position;
                int x = Mathf.RoundToInt(Mathf.InverseLerp(min.x, max.x, pos.x) * (w - 16)) + 8;
                int y = Mathf.RoundToInt(Mathf.InverseLerp(min.y, max.y, pos.z) * (h - 16)) + 8;
                Color32 c = r.IsPlayer
                    ? (Color32)Color.Lerp(r.Livery, Color.white, 0.35f)
                    : new Color32(160, 175, 200, 255);
                int rad = r.IsPlayer ? 3 : 2;
                for (int dx = -rad; dx <= rad; dx++)
                for (int dy = -rad; dy <= rad; dy++)
                {
                    int px = x + dx;
                    int py = y + dy;
                    if (px >= 0 && px < w && py >= 0 && py < h)
                        pixels[py * w + px] = c;
                }
            }
            minimapTexture.SetPixels32(pixels);
            minimapTexture.Apply(false);
        }

        private void UpdateSunGlare()
        {
            if (sunGlare == null || cam == null) return;
            float facing = Vector3.Dot(cam.transform.forward, SunDirection);
            float alpha = Mathf.Clamp01((facing - 0.55f) / 0.45f) * 0.85f;
            sunGlare.color = new Color(1f, 0.86f, 0.66f, alpha);
            if (alpha <= 0.01f) return;
            Vector3 vp = cam.WorldToViewportPoint(
                cam.transform.position + SunDirection * 400f);
            RectTransform rt = sunGlare.rectTransform;
            float refW = layoutPortrait ? 720f : 1200f;
            float refH = layoutPortrait ? 1280f : 675f;
            rt.anchoredPosition = new Vector2(
                (vp.x - 0.5f) * refW, (vp.y - 0.5f) * refH);
        }

        private static Texture2D GlareTexture()
        {
            const int s = 256;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = x / (float)s - 0.5f;
                float dy = y / (float)s - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                // Horizontal anamorphic streak.
                float streak = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(dy) * 9f), 2f) *
                               Mathf.Clamp01(1f - Mathf.Abs(dx) * 1.6f) * 0.35f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a + streak)));
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D VignetteTexture()
        {
            const int w = 256;
            const int h = 144;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x / (float)w - 0.5f) * 2f;
                float dy = (y / (float)h - 0.5f) * 2f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((d - 0.72f) / 0.62f) * 0.42f;
                tex.SetPixel(x, y, new Color(0f, 0f, 0.02f, a));
            }
            tex.Apply();
            return tex;
        }

        private static Sprite SpeedLinesSprite()
        {
            const int w = 256;
            const int h = 144;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            System.Random rng = new System.Random(42);
            float[] lineY = new float[46];
            float[] lineLen = new float[46];
            for (int i = 0; i < lineY.Length; i++)
            {
                lineY[i] = (float)rng.NextDouble() * h;
                lineLen[i] = 24f + (float)rng.NextDouble() * 70f;
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float edge = Mathf.Clamp01((Mathf.Abs(x / (float)w - 0.5f) - 0.30f) / 0.20f);
                float a = 0f;
                if (edge > 0f)
                {
                    for (int i = 0; i < lineY.Length; i++)
                    {
                        float fromEdge = x < w / 2 ? x : w - x;
                        if (Mathf.Abs(y - lineY[i]) < 1.2f && fromEdge < lineLen[i])
                            a = Mathf.Max(a, edge * (1f - fromEdge / lineLen[i]) * 0.8f);
                    }
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        // ---------------- Team selection menu ----------------
        // Original manager-style start screen: title, 11 team rows with
        // livery bands and driver codes, START RACE as the 12th grid
        // cell. The backdrop is translucent so the orbiting preview
        // car stays visible (right side in landscape, a clear band
        // between title and grid in portrait).

        private static Color TextOn(Color bg)
        {
            float lum = 0.2126f * bg.r + 0.7152f * bg.g + 0.0722f * bg.b;
            return lum > 0.55f ? new Color(0.05f, 0.05f, 0.07f) : Color.white;
        }

        private void BuildMenu(Transform canvas)
        {
            menuRoot = new GameObject("Team Select Menu");
            menuRoot.transform.SetParent(canvas, false);
            RectTransform rootRt = menuRoot.AddComponent<RectTransform>();
            Stretch(rootRt, 0f);
            Image backdrop = menuRoot.AddComponent<Image>();
            backdrop.color = new Color(0.01f, 0.02f, 0.04f, 0.34f);
            backdrop.raycastTarget = true;

            // Livery accent line across the very top.
            GameObject accentGo = new GameObject("Menu Accent");
            accentGo.transform.SetParent(menuRoot.transform, false);
            RectTransform accentRt = accentGo.AddComponent<RectTransform>();
            accentRt.anchorMin = new Vector2(0f, 1f);
            accentRt.anchorMax = new Vector2(1f, 1f);
            accentRt.pivot = new Vector2(0.5f, 1f);
            accentRt.anchoredPosition = Vector2.zero;
            accentRt.sizeDelta = new Vector2(0f, 7f);
            menuAccentImage = accentGo.AddComponent<Image>();
            menuAccentImage.raycastTarget = false;

            menuTitleText = Label(menuRoot.transform, "", 54,
                TextAnchor.MiddleCenter);
            menuTitleText.lineSpacing = 1.05f;
            Outline titleOutline =
                menuTitleText.gameObject.AddComponent<Outline>();
            titleOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            titleOutline.effectDistance = new Vector2(2f, -2f);

            GameObject gridGo = new GameObject("Team Grid");
            gridGo.transform.SetParent(menuRoot.transform, false);
            teamGridRt = gridGo.AddComponent<RectTransform>();
            teamGrid = gridGo.AddComponent<GridLayoutGroup>();
            teamGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            teamGrid.constraintCount = 2;
            teamGrid.childAlignment = TextAnchor.UpperLeft;

            for (int team = 0; team < TeamNames.Length; team++)
            {
                int captured = team;
                GameObject row = new GameObject("Team " + TeamNames[team]);
                row.transform.SetParent(gridGo.transform, false);
                Image rowImg = row.AddComponent<Image>();
                rowImg.color = new Color(0.03f, 0.04f, 0.07f, 0.88f);
                Button rowBtn = row.AddComponent<Button>();
                rowBtn.targetGraphic = rowImg;
                rowBtn.onClick.AddListener(() => SelectTeam(captured));
                teamRowImages.Add(rowImg);

                // Livery colour band down the left edge of the row.
                GameObject bandGo = new GameObject("Livery Band");
                bandGo.transform.SetParent(row.transform, false);
                RectTransform bandRt = bandGo.AddComponent<RectTransform>();
                bandRt.anchorMin = new Vector2(0f, 0f);
                bandRt.anchorMax = new Vector2(0f, 1f);
                bandRt.pivot = new Vector2(0f, 0.5f);
                bandRt.anchoredPosition = Vector2.zero;
                bandRt.sizeDelta = new Vector2(16f, 0f);
                Image bandImg = bandGo.AddComponent<Image>();
                // Brightened a touch so near-black liveries still read.
                bandImg.color = Color.Lerp(TeamColors[team], Color.white, 0.18f);
                bandImg.raycastTarget = false;

                string label = "<b>" + TeamNames[team] + "</b>\n" +
                    DriverCodes[team, 0] + "  /  " + DriverCodes[team, 1];
                teamRowLabels.Add(label);
                Text rowText = Label(row.transform, label, 19,
                    TextAnchor.MiddleLeft);
                rowText.lineSpacing = 0.98f;
                Stretch(rowText.rectTransform, 2f);
                rowText.rectTransform.offsetMin = new Vector2(30f, 2f);
                rowText.rectTransform.offsetMax = new Vector2(-8f, -2f);
                teamRowTexts.Add(rowText);
            }

            // START RACE fills the 12th cell, in the selected livery.
            GameObject startGo = new GameObject("Start Race Button");
            startGo.transform.SetParent(gridGo.transform, false);
            startButtonImage = startGo.AddComponent<Image>();
            Button startBtn = startGo.AddComponent<Button>();
            startBtn.targetGraphic = startButtonImage;
            startBtn.onClick.AddListener(StartRace);
            startButtonText = Label(startGo.transform, "START RACE >", 23,
                TextAnchor.MiddleCenter);
            startButtonText.fontStyle = FontStyle.Bold;
            Stretch(startButtonText.rectTransform, 2f);

            menuInfoText = Label(menuRoot.transform, "", 17,
                TextAnchor.MiddleCenter);
            menuInfoText.horizontalOverflow = HorizontalWrapMode.Wrap;
            menuInfoText.lineSpacing = 1.1f;
            Outline infoOutline =
                menuInfoText.gameObject.AddComponent<Outline>();
            infoOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            infoOutline.effectDistance = new Vector2(1.5f, -1.5f);

            LayoutMenu(Screen.height > Screen.width);
            RefreshTeamRows();
        }

        private void LayoutMenu(bool portrait)
        {
            if (menuRoot == null) return;
            if (portrait)
            {
                // Title top, grid low: the band between them is the
                // car-preview window.
                SetRect(menuTitleText.rectTransform, new Vector2(0.5f, 1f),
                    new Vector2(0f, -16f), new Vector2(680f, 122f));
                menuTitleText.alignment = TextAnchor.MiddleCenter;
                menuTitleText.text =
                    "<size=58><b>F1 MANAGER</b></size>\n" +
                    "<size=24>SELECT YOUR TEAM</size>";
                teamGrid.cellSize = new Vector2(332f, 86f);
                teamGrid.spacing = new Vector2(10f, 10f);
                SetRect(teamGridRt, new Vector2(0f, 0f),
                    new Vector2(23f, 92f), new Vector2(674f, 566f));
                foreach (Text t in teamRowTexts) t.fontSize = 25;
                if (startButtonText != null) startButtonText.fontSize = 30;
                SetRect(menuInfoText.rectTransform, new Vector2(0.5f, 0f),
                    new Vector2(0f, 14f), new Vector2(680f, 64f));
                menuInfoText.alignment = TextAnchor.MiddleCenter;
                menuInfoText.fontSize = 20;
            }
            else
            {
                // Panel on the left, preview car on the right.
                SetRect(menuTitleText.rectTransform, new Vector2(0f, 1f),
                    new Vector2(24f, -14f), new Vector2(640f, 90f));
                menuTitleText.alignment = TextAnchor.MiddleLeft;
                menuTitleText.text =
                    "<size=46><b>F1 MANAGER</b></size>\n" +
                    "<size=21>SELECT YOUR TEAM</size>";
                teamGrid.cellSize = new Vector2(302f, 54f);
                teamGrid.spacing = new Vector2(8f, 8f);
                SetRect(teamGridRt, new Vector2(0f, 0f),
                    new Vector2(24f, 56f), new Vector2(612f, 364f));
                foreach (Text t in teamRowTexts) t.fontSize = 19;
                if (startButtonText != null) startButtonText.fontSize = 23;
                SetRect(menuInfoText.rectTransform, new Vector2(0f, 0f),
                    new Vector2(24f, 8f), new Vector2(612f, 40f));
                menuInfoText.alignment = TextAnchor.MiddleLeft;
                menuInfoText.fontSize = 16;
            }
            RefreshTeamRows();
        }

        private void RefreshTeamRows()
        {
            if (teamRowImages.Count == 0) return;
            for (int i = 0; i < teamRowImages.Count; i++)
            {
                bool selected = i == selectedTeam;
                if (selected)
                {
                    Color bg = Color.Lerp(TeamColors[i], Color.black, 0.38f);
                    bg.a = 0.97f;
                    teamRowImages[i].color = bg;
                    teamRowTexts[i].color = TextOn(bg);
                }
                else
                {
                    teamRowImages[i].color =
                        new Color(0.03f, 0.04f, 0.07f, 0.88f);
                    teamRowTexts[i].color = new Color(1f, 1f, 1f, 0.92f);
                }
                teamRowTexts[i].text =
                    (selected ? "> " : "  ") + teamRowLabels[i];
            }
            if (startButtonImage != null)
            {
                Color startBg = Color.Lerp(TeamColors[selectedTeam],
                    Color.black, 0.12f);
                startBg.a = 0.97f;
                startButtonImage.color = startBg;
                if (startButtonText != null)
                    startButtonText.color = TextOn(startBg);
            }
            if (menuAccentImage != null)
                menuAccentImage.color = Color.Lerp(
                    TeamColors[selectedTeam], Color.white, 0.15f);
            if (menuInfoText != null)
            {
                string codes = DriverCodes[selectedTeam, 0] + " / " +
                               DriverCodes[selectedTeam, 1];
                menuInfoText.text = layoutPortrait
                    ? "YOUR TEAM: " + TeamNames[selectedTeam] + " - " +
                      codes + "  |  " + TotalLaps + " LAPS\n" +
                      "Tap a team to preview its car, then START RACE."
                    : TeamNames[selectedTeam] + ": " + codes + "  |  " +
                      TotalLaps + " LAPS  |  Tap a team, then START RACE";
            }
        }

        // ---------------- UI helpers ----------------

        private GameObject Panel(Transform parent, Vector2 anchor,
            Vector2 anchoredPos, Vector2 size)
        {
            GameObject go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(anchor.x, anchor.y);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.02f, 0.03f, 0.05f, 0.72f);
            GameObject strip = new GameObject("Accent Strip");
            strip.transform.SetParent(go.transform, false);
            RectTransform stripRt = strip.AddComponent<RectTransform>();
            stripRt.anchorMin = new Vector2(0f, 1f);
            stripRt.anchorMax = new Vector2(1f, 1f);
            stripRt.pivot = new Vector2(0.5f, 1f);
            stripRt.anchoredPosition = Vector2.zero;
            stripRt.sizeDelta = new Vector2(0f, 5f);
            Image stripImg = strip.AddComponent<Image>();
            stripImg.color = new Color(0.85f, 0.05f, 0.09f, 0.55f);
            stripImg.raycastTarget = false;
            accentStrips.Add(stripImg);
            return go;
        }

        private Text Label(Transform parent, string text, int size, TextAnchor anchor)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            Text t = go.AddComponent<Text>();
            t.text = text;
            t.font = UiFont();
            t.fontSize = size;
            t.alignment = anchor;
            t.color = Color.white;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private void Stretch(RectTransform rt, float pad)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);
        }

        private void AddButton(Transform parent, string label,
            UnityEngine.Events.UnityAction action)
        {
            GameObject go = new GameObject("Button " + label);
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = new Color(0.75f, 0.05f, 0.08f, 0.92f);
            Button button = go.AddComponent<Button>();
            button.targetGraphic = img;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.95f, 0.15f, 0.18f, 1f);
            colors.pressedColor = new Color(0.45f, 0.03f, 0.05f, 1f);
            button.colors = colors;
            button.onClick.AddListener(action);

            Text t = Label(go.transform, label, 20, TextAnchor.MiddleCenter);
            t.fontStyle = FontStyle.Bold;
            orderButtonTexts.Add(t);
            Stretch(t.rectTransform, 2f);
        }
    }
}
