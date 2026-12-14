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
    }

    /// <summary>
    /// Runtime bootstrap + race simulation + pit-wall HUD.
    /// The whole prototype scene is generated procedurally so the project does
    /// not depend on fragile hand-authored scene data.
    /// </summary>
    public class RaceManager : MonoBehaviour
    {
        private const int TotalLaps = 12;
        private readonly List<Racer> racers = new List<Racer>();
        private TrackData track;
        private Camera cam;
        private PaceMode paceMode = PaceMode.Balanced;
        private CameraMode cameraMode = CameraMode.Chase;
        private bool holdPosition;
        private bool swapRequested;
        private Racer swapLeader;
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
            SetRadio("工程師：歡迎來到鈴鹿。兩位車手都準備好了，聽你指揮。");
        }

        private void SetupEnvironment()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Golden hour: warm haze swallowing the far end of the circuit.
            RenderSettings.fogColor = new Color(0.93f, 0.76f, 0.57f);
            RenderSettings.fogStartDistance = 170f;
            RenderSettings.fogEndDistance = 780f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.88f, 0.72f, 0.58f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.60f, 0.50f);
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
            cam.backgroundColor = new Color(0.97f, 0.81f, 0.60f);
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1200f;
            cam.fieldOfView = 66f;
            camGo.AddComponent<AudioListener>();

            GameObject sunGo = new GameObject("Sun");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.95f;
            sun.color = new Color(1f, 0.72f, 0.44f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.25f;
            // Low sun ahead of the main straight: long shadows toward camera,
            // warm rim light on the cars, like the reference screenshot.
            sunGo.transform.rotation = Quaternion.Euler(15f, -102f, 0f);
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
                    if (face == 2) c = new Color(0.62f, 0.66f, 0.78f);       // up
                    else if (face == 3) c = new Color(0.30f, 0.27f, 0.19f);  // down
                    else
                        c = Color.Lerp(new Color(0.45f, 0.38f, 0.28f),
                            new Color(0.98f, 0.80f, 0.58f),
                            Mathf.Clamp01(v * 1.4f - 0.15f));
                    // Sun glint on one side face for paint highlights.
                    if (face == 0)
                    {
                        float d = Vector2.Distance(
                            new Vector2(x, y), new Vector2(size * 0.72f, size * 0.78f));
                        if (d < size * 0.22f) c = Color.Lerp(c, new Color(1f, 0.82f, 0.55f), 0.92f);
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
                    bool isPlayer = team == 1; // Ferrari by default.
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
                        Distance = -grid * 11f,
                        SpeedKmh = 0f,
                        BasePace = 1.015f - team * 0.004f + (d == 0 ? 0.004f : 0f)
                                   + Random.Range(-0.003f, 0.003f),
                        TyreWear = Random.Range(0f, 4f),
                        Lateral = (grid % 2 == 0 ? -2.4f : 2.4f),
                        Root = car.transform,
                        Wheels = wheels,
                        Position = grid + 1
                    };
                    racers.Add(r);
                    grid++;
                }
            }
            UpdateCarTransforms(0f);
        }

        private void Update()
        {
            AdaptHudToScreen();
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            raceTime += dt;
            Simulate(dt);
            UpdateCarTransforms(dt);
            UpdateCamera(dt);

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
            // Player team orders.
            float playerPace = paceMode == PaceMode.Attack ? 1.025f
                : paceMode == PaceMode.SaveTyres ? 0.975f : 1.0f;
            float wearRate = paceMode == PaceMode.Attack ? 0.55f
                : paceMode == PaceMode.SaveTyres ? 0.16f : 0.32f;

            foreach (Racer r in racers)
            {
                float curvature = track.CurvatureAhead(r.Distance + 55f);
                float cornerLimit = Mathf.Lerp(318f, 105f, Mathf.Clamp01(curvature * 2.4f));
                float pace = r.BasePace;
                if (r.IsPlayer) pace *= playerPace;
                if (swapRequested && r.IsPlayer)
                {
                    // Trailing teammate gets a clear run; leader lifts slightly.
                    Racer other = OtherPlayer(r);
                    pace *= r.Distance < other.Distance ? 1.045f : 0.965f;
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
                        SetRadio("工程師：" + r.Code + " 進站完成，新胎出站。");
                    }
                }

                float accel = target > r.SpeedKmh ? 62f : 150f;
                r.SpeedKmh = Mathf.MoveTowards(r.SpeedKmh, target, accel * dt);
                r.Distance += r.SpeedKmh / 3.6f * dt;
                if (r.IsPlayer) r.TyreWear += wearRate * dt;
                else r.TyreWear += 0.30f * dt;

                // Gentle lateral movement so the field does not look railed.
                float desiredLateral = Mathf.Sin(r.Distance * 0.012f + r.Position) * 2.6f;
                r.Lateral = Mathf.MoveTowards(r.Lateral, desiredLateral, 1.6f * dt);
            }

            // Hold position: trailing player car may not pass its teammate.
            if (holdPosition)
            {
                Racer a = racers[2];
                Racer b = racers[3];
                Racer leader = a.Distance > b.Distance ? a : b;
                Racer trailer = leader == a ? b : a;
                if (trailer.Distance > leader.Distance - 9f)
                {
                    trailer.Distance = leader.Distance - 9f;
                    trailer.SpeedKmh = Mathf.Min(trailer.SpeedKmh, leader.SpeedKmh);
                }
            }

            if (swapRequested && swapLeader != null)
            {
                Racer currentLeader = racers[2].Distance > racers[3].Distance
                    ? racers[2] : racers[3];
                if (currentLeader != swapLeader)
                {
                    swapRequested = false;
                    swapLeader = null;
                    SetRadio("工程師：換位完成，謝謝配合。");
                }
            }

            List<Racer> sorted = new List<Racer>(racers);
            sorted.Sort((x, y) => y.Distance.CompareTo(x.Distance));
            for (int i = 0; i < sorted.Count; i++) sorted[i].Position = i + 1;
        }

        private Racer OtherPlayer(Racer r)
        {
            return r == racers[2] ? racers[3] : racers[2];
        }

        private Racer Hero()
        {
            return racers[2].Distance >= racers[3].Distance ? racers[2] : racers[3];
        }

        private void UpdateCarTransforms(float dt)
        {
            foreach (Racer r in racers)
            {
                Vector3 pos;
                Vector3 tangent;
                track.Sample(r.Distance, out pos, out tangent);
                Vector3 side = new Vector3(tangent.z, 0f, -tangent.x);
                // Body language: pitch under accel/braking, roll and a
                // slight yaw slip through corners, tiny ride-height bob.
                float accel = dt > 0.0001f ? (r.SpeedKmh - r.PrevSpeed) / dt : 0f;
                r.PrevSpeed = r.SpeedKmh;
                float curvature = track.CurvatureAhead(r.Distance + 18f);
                Vector3 aheadPos;
                Vector3 aheadTangent;
                track.Sample(r.Distance + 30f, out aheadPos, out aheadTangent);
                float turnSign = Mathf.Sign(Vector3.Cross(tangent, aheadTangent).y);
                float speed01 = Mathf.Clamp01(r.SpeedKmh / 320f);
                float pitch = Mathf.Clamp(-accel * 0.012f, -1.6f, 2.2f);
                float roll = turnSign * Mathf.Clamp01(curvature * 2.2f) * 2.4f * speed01;
                float bob = Mathf.Sin(r.Distance * 0.55f + r.Position * 2.1f) *
                            0.012f * speed01;
                r.Root.position = pos + side * r.Lateral +
                                  Vector3.up * (0.02f + bob);
                if (tangent.sqrMagnitude > 0.001f)
                {
                    Quaternion heading = Quaternion.LookRotation(tangent, Vector3.up);
                    r.Root.rotation = heading *
                        Quaternion.Euler(pitch, turnSign * curvature * 2.0f, roll);
                }

                r.WheelAngle += r.SpeedKmh / 3.6f / 0.36f * Mathf.Rad2Deg * dt;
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
                float back = 7.6f + speed01 * 1.7f;
                float height = 1.82f + speed01 * 0.45f;
                Vector3 desired = heroPos - forward * back + side * 0.65f +
                                  Vector3.up * height;
                cam.transform.position = Vector3.Lerp(
                    cam.transform.position, desired, 1f - Mathf.Exp(-9f * dt));
                Vector3 look = heroPos + forward * (13f + speed01 * 6f) +
                               Vector3.up * 0.72f;
                look += Vector3.up * Mathf.Sin(Time.time * 29f) * 0.035f * speed01;
                look += side * Mathf.Sin(Time.time * 23f) * 0.024f * speed01;
                cam.transform.LookAt(look);
                float bank = Mathf.Clamp01(curvature * 2.0f) * 2.2f;
                cam.transform.Rotate(0f, 0f, bank * (hero.Lateral >= 0f ? 1f : -1f),
                    Space.Self);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 62f + speed01 * 20f, dt * 3f);
                broadcastInit = false;
            }
            else if (cameraMode == CameraMode.Onboard)
            {
                // T-cam style: just above the airbox, halo in frame edges.
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                cam.transform.position = heroPos + forward * -0.55f +
                    side * 0.06f + Vector3.up * 1.42f +
                    Vector3.up * Mathf.Sin(Time.time * 41f) * 0.008f * speed01;
                cam.transform.LookAt(heroPos + forward * 42f + Vector3.up * 0.85f);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 72f + speed01 * 12f, dt * 3f);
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
            // Portrait: match width so panels fit; landscape: balanced.
            hudScaler.matchWidthOrHeight = aspect < 1f ? 0f : 0.5f;
            bool portrait = aspect < 1.05f;
            if (!layoutInit || portrait != layoutPortrait)
            {
                layoutInit = true;
                layoutPortrait = portrait;
                LayoutHud(portrait);
            }
        }

        // Reposition panels so nothing overlaps in portrait (tower and
        // minimap shrink, order bar wraps to two rows via narrower width).
        private void LayoutHud(bool portrait)
        {
            if (towerRt == null) return;
            if (portrait)
            {
                towerRt.sizeDelta = new Vector2(188f, 330f);
                heroRt.sizeDelta = new Vector2(248f, 112f);
                heroRt.anchoredPosition = new Vector2(-10f, 150f);
                mapRt.sizeDelta = new Vector2(158f, 124f);
                mapRt.anchoredPosition = new Vector2(10f, 150f);
                radioRt.sizeDelta = new Vector2(500f, 44f);
                barRt.sizeDelta = new Vector2(620f, 116f);
                if (orderGrid != null)
                {
                    orderGrid.constraintCount = 4;
                    orderGrid.cellSize = new Vector2(143f, 54f);
                }
                if (sectorRt != null)
                {
                    sectorRt.sizeDelta = new Vector2(176f, 48f);
                    sectorRt.anchoredPosition = new Vector2(-10f, -66f);
                }
                modeRt.anchoredPosition = new Vector2(0f, 138f);
                modeRt.sizeDelta = new Vector2(560f, 34f);
            }
            else
            {
                towerRt.sizeDelta = new Vector2(215f, 372f);
                heroRt.sizeDelta = new Vector2(282f, 132f);
                heroRt.anchoredPosition = new Vector2(-14f, 14f);
                mapRt.sizeDelta = new Vector2(190f, 150f);
                mapRt.anchoredPosition = new Vector2(14f, 96f);
                radioRt.sizeDelta = new Vector2(560f, 44f);
                barRt.sizeDelta = new Vector2(760f, 62f);
                if (orderGrid != null)
                {
                    orderGrid.constraintCount = 7;
                    orderGrid.cellSize = new Vector2(102f, 54f);
                }
                if (sectorRt != null)
                {
                    sectorRt.sizeDelta = new Vector2(210f, 54f);
                    sectorRt.anchoredPosition = new Vector2(-14f, -72f);
                }
                modeRt.anchoredPosition = new Vector2(0f, 84f);
                modeRt.sizeDelta = new Vector2(460f, 34f);
            }
        }

        private void ToggleFullscreen()
        {
            try
            {
                Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
                Screen.fullScreen = !Screen.fullScreen;
                SetRadio(Screen.fullScreen
                    ? "全螢幕開啟（若沒反應，請點播放器右上角的放大圖示）"
                    : "全螢幕關閉");
            }
            catch (System.Exception)
            {
                // Unsupported on some iOS Safari contexts: never freeze.
                SetRadio("這個瀏覽器不支援全螢幕，請點播放器右上角的放大圖示");
            }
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
            hudScaler.referenceResolution = new Vector2(1280f, 720f);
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
            sunGlare.color = new Color(1f, 0.80f, 0.52f, 0f);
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
            timingText = Label(tower.transform, "", 17, TextAnchor.UpperLeft);
            Stretch(timingText.rectTransform, 10f);

            // Hero / speed block (bottom right, like the reference video).
            GameObject heroPanel = Panel(canvasGo.transform, new Vector2(1f, 0f),
                new Vector2(-14f, 14f), new Vector2(282f, 132f));
            heroRt = heroPanel.GetComponent<RectTransform>();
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
            sectorText = Label(sectorPanel.transform, "", 24, TextAnchor.MiddleCenter);
            sectorText.fontStyle = FontStyle.Bold;
            Stretch(sectorText.rectTransform, 6f);

            // Radio line (top centre).
            GameObject radioPanel = Panel(canvasGo.transform, new Vector2(0.5f, 1f),
                new Vector2(0f, -14f), new Vector2(560f, 44f));
            radioRt = radioPanel.GetComponent<RectTransform>();
            radioText = Label(radioPanel.transform, "", 18, TextAnchor.MiddleCenter);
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
            GridLayoutGroup layout = bar.AddComponent<GridLayoutGroup>();
            orderGrid = layout;
            layout.cellSize = new Vector2(102f, 54f);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 7;
            layout.spacing = new Vector2(8f, 8f);
            layout.childAlignment = TextAnchor.MiddleCenter;

            AddButton(bar.transform, "進攻", () =>
            {
                paceMode = PaceMode.Attack;
                SetRadio("工程師：收到，全力進攻，注意輪胎溫度。");
            });
            AddButton(bar.transform, "平衡", () =>
            {
                paceMode = PaceMode.Balanced;
                SetRadio("工程師：平衡模式，維持節奏。");
            });
            AddButton(bar.transform, "保胎", () =>
            {
                paceMode = PaceMode.SaveTyres;
                SetRadio("工程師：保胎模式，管理輪胎到進站窗口。");
            });
            AddButton(bar.transform, "進站", PitPlayerCar);
            AddButton(bar.transform, "換位", () =>
            {
                swapRequested = true;
                swapLeader = racers[2].Distance > racers[3].Distance ? racers[2] : racers[3];
                holdPosition = false;
                SetRadio("工程師：車隊指令，交換位置，不要纏鬥。");
            });
            AddButton(bar.transform, "不要競爭", () =>
            {
                holdPosition = !holdPosition;
                swapRequested = false;
                SetRadio(holdPosition
                    ? "工程師：保持位置，不要互相進攻。"
                    : "工程師：解除限制，可以自由競爭。");
            });
            AddButton(bar.transform, "鏡頭", () =>
            {
                cameraMode = (CameraMode)(((int)cameraMode + 1) % 4);
                SetRadio("鏡頭：" + CameraName());
            });

            // Fullscreen toggle (top right, user-gesture driven, guarded).
            GameObject fsGo = new GameObject("Fullscreen Button");
            fsGo.transform.SetParent(canvasGo.transform, false);
            RectTransform fsRt = fsGo.AddComponent<RectTransform>();
            fsRt.anchorMin = new Vector2(1f, 1f);
            fsRt.anchorMax = new Vector2(1f, 1f);
            fsRt.pivot = new Vector2(1f, 1f);
            fsRt.anchoredPosition = new Vector2(-14f, -14f);
            fsRt.sizeDelta = new Vector2(128f, 46f);
            Image fsImg = fsGo.AddComponent<Image>();
            fsImg.color = new Color(0.05f, 0.07f, 0.12f, 0.88f);
            Button fsButton = fsGo.AddComponent<Button>();
            fsButton.targetGraphic = fsImg;
            fsButton.onClick.AddListener(ToggleFullscreen);
            Text fsText = Label(fsGo.transform, "⛶ 全螢幕", 19, TextAnchor.MiddleCenter);
            fsText.fontStyle = FontStyle.Bold;
            Stretch(fsText.rectTransform, 2f);

            GameObject modePanel = Panel(canvasGo.transform, new Vector2(0.5f, 0f),
                new Vector2(0f, 84f), new Vector2(460f, 34f));
            modeRt = modePanel.GetComponent<RectTransform>();
            modeText = Label(modePanel.transform, "", 17, TextAnchor.MiddleCenter);
            Stretch(modeText.rectTransform, 4f);
        }

        private string CameraName()
        {
            if (cameraMode == CameraMode.Chase) return "低角度追車";
            if (cameraMode == CameraMode.Broadcast) return "電視轉播";
            if (cameraMode == CameraMode.Helicopter) return "直升機";
            return "車載";
        }

        private void PitPlayerCar()
        {
            Racer target = racers[2].TyreWear >= racers[3].TyreWear ? racers[2] : racers[3];
            if (target.PitTimer > 0f)
            {
                SetRadio("工程師：" + target.Code + " 已經在進站了。");
                return;
            }
            target.PitTimer = 7f;
            target.PitStops++;
            SetRadio("工程師：" + target.Code + "，Box Box，這圈進站換胎。");
        }

        private void SetRadio(string message)
        {
            if (radioText != null) radioText.text = message;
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
                sb.AppendLine((r.IsPlayer ? "▶ " : "   ") + (i + 1) +
                              "  <color=#" + hex + ">●</color> " + r.Code +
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
                drsText.text = drs ? "DRS 可用" : "DRS --";
                drsText.color = drs
                    ? new Color(0.25f, 0.95f, 0.45f)
                    : new Color(1f, 1f, 1f, 0.45f);
            }
            if (speedOverlay != null)
            {
                float a = Mathf.Clamp01((hero.SpeedKmh - 190f) / 130f) * 0.55f;
                speedOverlay.color = new Color(1f, 1f, 1f, a);
            }

            string pace = paceMode == PaceMode.Attack ? "進攻"
                : paceMode == PaceMode.SaveTyres ? "保胎" : "平衡";
            modeText.text = "Ferrari 領隊指令：" + pace +
                (holdPosition ? "｜不要競爭" : "") +
                "｜LEC 胎耗 " + Mathf.RoundToInt(racers[2].TyreWear) + "%" +
                "｜HAM 胎耗 " + Mathf.RoundToInt(racers[3].TyreWear) + "%" +
                "｜" + CameraName();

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
                    ? new Color32(255, 40, 40, 255)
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
            sunGlare.color = new Color(1f, 0.80f, 0.52f, alpha);
            if (alpha <= 0.01f) return;
            Vector3 vp = cam.WorldToViewportPoint(
                cam.transform.position + SunDirection * 400f);
            RectTransform rt = sunGlare.rectTransform;
            rt.anchoredPosition = new Vector2(
                (vp.x - 0.5f) * 1280f, (vp.y - 0.5f) * 720f);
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
            Stretch(t.rectTransform, 2f);
        }
    }
}
