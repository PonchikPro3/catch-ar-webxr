using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using WebXR;

namespace CatchAR
{
    public enum GamePhase { ModeSelection, Placing, Countdown, Playing, Result, Scanning }
    public enum CatchMode { Falling, SurfaceScanDebug }

    public sealed class CatchGame : MonoBehaviour
    {
        [Header("Scene references")]
        public WebXRCamera xrCamera;
        public WebXRController[] controllers;
        public CatchHud hud;
        public RoomSurfaceScanner scanner;
        public CatchMode SelectedMode { get; private set; }
        public CatchTarget targetPrefab;
        public Transform arena;
        public GameObject placementMarker;
        public GameObject demoEnvironment;
        public CatchAudio sounds;
        [Header("Round")]
        [Min(5)] public float roundDuration = 60;
        [Min(1)] public int maxTargets = 5;
        [Header("Falling objects")]
        [Min(1)] public float spawnDistance = 2.5f;
        [Range(.1f, 1.2f)] public float spawnHeightAboveCamera = .5f;
        [Min(.05f)] public float initialFallSpeed = .28f;
        [Min(0)] public float fallAcceleration = .14f;

        public GamePhase Phase { get; private set; }
        public int Score { get; private set; }
        public int Caught { get; private set; }
        public int Missed { get; private set; }
        public int Combo { get; private set; }
        public float Remaining { get; private set; }
        public int Best { get; private set; }
        public int BestSurfaceTime { get; private set; }
        public bool NewRecord { get; private set; }
        const string BestScoreKey = "CatchAR.Best";
        const string BestSurfaceTimeKey = "CatchAR.BestSurfaceHundredths";
        public const int SurfaceCatchGoal = 10;
        public bool IsSurfaceMode => SelectedMode == CatchMode.SurfaceScanDebug;
        public float Elapsed { get; private set; }
        public bool IsAR => WebXRManager.Instance != null && WebXRManager.Instance.XRState == WebXRState.AR;
        public int ActiveTargets => targets.Count;
        public IReadOnlyList<CatchTarget> Targets => targets;
        public float GroundHeight { get; private set; }
        public bool SimulationActive => visible && Phase == GamePhase.Playing;
        public Camera ViewCamera => xrCamera.GetCamera(IsAR ? WebXRCamera.CameraID.LeftAR : WebXRCamera.CameraID.Main);
        readonly List<CatchTarget> targets = new List<CatchTarget>();
        readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        Vector3 floorPoint;
        float floorSampleHeight, floorStableSince, lastFloorSample, phaseTime, nextSpawn, lastCatch = -100;
        int spawned, lastActionFrame = -1, lastCountdownSecond;
        bool visible = true;
        float arRequestUntil;
        bool hasFloorSample;
        const float FloorSampleTimeout = .25f;
        const float FloorStabilityTime = .22f;
        const float FloorHeightTolerance = .035f;
        const float HorizontalNormal = .9848f; // 10 degrees from vertical.
        bool GroundHitAvailable => hasFloorSample && Time.unscaledTime - lastFloorSample < FloorSampleTimeout &&
            lastFloorSample - floorStableSince >= FloorStabilityTime;

        void OnEnable()
        {
            WebXRManager.OnXRChange += XRChanged;
            WebXRManager.OnViewerHitTestUpdate += HitUpdated;
            WebXRManager.OnVisibilityChange += VisibilityChanged;
            Application.onBeforeRender += ProtectPlayerSpace;
        }

        void OnDisable()
        {
            if (scanner != null) scanner.End();
            WebXRManager.OnXRChange -= XRChanged;
            WebXRManager.OnViewerHitTestUpdate -= HitUpdated;
            WebXRManager.OnVisibilityChange -= VisibilityChanged;
            Application.onBeforeRender -= ProtectPlayerSpace;
        }

        void Start()
        {
            LoadRecords();
            Phase = GamePhase.ModeSelection;
            placementMarker.SetActive(false);
            hud.Bind(this);
        }

        void Update()
        {
            if (!visible) return;
            phaseTime += Time.deltaTime;
            if (arRequestUntil > 0 && Time.unscaledTime >= arRequestUntil)
            {
                arRequestUntil = 0;
                hud.SetModeButtonsEnabled(true);
                if (!IsAR) hud.ShowMenuNotice("Камера не завелась. Разреши доступ и попробуй ещё раз.");
            }
            if (Phase == GamePhase.Placing)
            {
                bool found = GroundHitAvailable;
                placementMarker.SetActive(found);
                if (found) placementMarker.transform.SetPositionAndRotation(floorPoint + Vector3.up * .012f, Quaternion.Euler(90, 0, 0));
                hud.SetPlacement(found, phaseTime > 5);
            }
            if (Phase == GamePhase.Countdown && phaseTime >= 3)
            {
                Phase = GamePhase.Playing;
                phaseTime = 0;
                nextSpawn = 0;
                sounds?.StartRound();
            }
            else if (Phase == GamePhase.Countdown)
            {
                int second = 3 - Mathf.FloorToInt(phaseTime);
                if (second != lastCountdownSecond)
                {
                    lastCountdownSecond = second;
                    sounds?.Countdown();
                }
            }
            if (Phase == GamePhase.Scanning && scanner.IsComplete) BeginCountdown();
            if (Phase == GamePhase.Playing)
            {
                if (IsSurfaceMode)
                {
                    Elapsed += Time.deltaTime;
                    if (Time.time >= nextSpawn)
                    {
                        while (targets.Count < 3 && Caught + targets.Count < SurfaceCatchGoal)
                            if (!SpawnSurfaceTarget()) break;
                        nextSpawn = Time.time + .2f;
                    }
                }
                else
                {
                    int previousSecond = Mathf.CeilToInt(Remaining);
                    Remaining = Mathf.Max(0, Remaining - Time.deltaTime);
                    int second = Mathf.CeilToInt(Remaining);
                    if (second > 0 && second != previousSecond) sounds?.Tick(second <= 10);
                    if (Remaining <= 0) EndRound();
                    else if (Time.time >= nextSpawn && targets.Count < maxTargets)
                    {
                        SpawnTarget();
                        nextSpawn = Time.time + Mathf.Lerp(1.05f, .60f, 1 - Remaining / roundDuration);
                    }
                }
            }
            hud.Refresh(phaseTime);
        }

        void LateUpdate()
        {
            if (!visible) return;
            ProtectPlayerSpace();
            HandleInput();
        }

        [BeforeRenderOrder(10000)]
        void ProtectPlayerSpace()
        {
            if (!SimulationActive) return;
            foreach (var target in targets)
                if (target != null && !target.Resolved) target.KeepClearOfPlayer(ViewCamera.transform, spawnDistance);
        }

        bool IsUIAt(Vector2 point)
        {
            if (EventSystem.current == null) return false;
            uiHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, uiHits);
            foreach (var hit in uiHits)
                if (hit.module is UnityEngine.UI.GraphicRaycaster) return true;
            return false;
        }

        void HandleInput()
        {
            // WebXR Export forwards screen-based AR selects as touch events. Handheld XR
            // controllers use the ray path above; lastActionFrame prevents duplicate actions.
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                Vector2 point = Touchscreen.current.primaryTouch.position.ReadValue();
                if (IsUIAt(point)) return;
                Act(ViewCamera.ScreenPointToRay(point), point);
                return;
            }
            else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                Vector2 point = Mouse.current.position.ReadValue();
                if (IsUIAt(point)) return;
                Act(ViewCamera.ScreenPointToRay(point), point);
                return;
            }
            foreach (var controller in controllers)
            {
                if (!controller.isControllerActive || !controller.GetButtonDown(WebXRController.ButtonTypes.Trigger)) continue;
                Act(new Ray(controller.transform.position, controller.transform.forward));
                return;
            }
        }

        public void Act(Ray ray, Vector2? screenPoint = null)
        {
            if (lastActionFrame == Time.frameCount) return;
            lastActionFrame = Time.frameCount;
            if (Phase == GamePhase.Placing) { PlaceArena(); return; }
            // A select after the result starts another round even on headsets without mouse UI.
            if (Phase == GamePhase.Result && phaseTime > 1) { Restart(); return; }
            if (Phase != GamePhase.Playing) return;
            CatchTarget selected = null;
            float closest = float.PositiveInfinity;
            foreach (var candidate in targets)
            {
                if (candidate == null || candidate.Resolved || !candidate.gameObject.activeInHierarchy) continue;
                Bounds bounds = TargetPicking.VisibleBounds(candidate);
                float distance;
                if (screenPoint.HasValue)
                {
                    distance = ViewCamera.WorldToScreenPoint(bounds.center).z;
                    float padding = Mathf.Clamp(Screen.height * .016f, 10, 24);
                    if (distance <= ViewCamera.nearClipPlane || distance > 12 ||
                        !TargetPicking.ScreenHit(ViewCamera, bounds, screenPoint.Value, padding)) continue;
                }
                else if (!TargetPicking.RayHit(ray, bounds, out distance) || distance > 12) continue;
                if (distance < closest) { closest = distance; selected = candidate; }
            }
            if (selected != null)
            {
                selected.Catch(screenPoint);
            }
            else
            {
                Combo = 0;
            }
        }

        public void StartAR()
        {
#if UNITY_EDITOR
            if (SelectedMode == CatchMode.SurfaceScanDebug) BeginRoomScan();
            else StartDemo();
#else
            if (WebXRManager.Instance == null || !WebXRManager.Instance.isSupportedAR)
            {
                hud.ShowMenuNotice("Дурачкам нужна AR. Открой игру в Chrome на Android с ARCore.");
                return;
            }
            hud.SetModeButtonsEnabled(false);
            arRequestUntil = Time.unscaledTime + 8;
            RoomSurfaceScanner.Configure(SelectedMode == CatchMode.SurfaceScanDebug);
            WebXRManager.Instance.ToggleAR();
#endif
        }

        public void StartDemo()
        {
            if (IsAR) return;
            scanner.End();
            xrCamera.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            GroundHeight = .125f;
            arena.SetPositionAndRotation(new Vector3(0, GroundHeight, 3), Quaternion.identity);
            BeginCountdown();
        }

        public void PlaceArena()
        {
            if (Phase != GamePhase.Placing || !GroundHitAvailable) return;
            var camera = ViewCamera.transform;
            Vector3 forward = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            // The reticle defines a fixed ground plane. Existing objects stay in
            // world space; new objects appear around the player's current position.
            GroundHeight = floorPoint.y;
            Vector3 center = new Vector3(camera.position.x, GroundHeight, camera.position.z);
            arena.SetPositionAndRotation(center, Quaternion.LookRotation(forward, Vector3.up));
            placementMarker.SetActive(false);
            WebXRManager.Instance.StopViewerHitTest();
            BeginCountdown();
        }

        public void Restart()
        {
            if (IsSurfaceMode)
            {
                if (scanner.IsComplete && scanner.Count > 0) BeginCountdown();
                else BeginRoomScan();
                return;
            }
            if (IsAR) BeginCountdown();
            else StartDemo();
        }

        public void ReturnToMenu()
        {
            scanner.End();
            ClearTargets();
            Phase = GamePhase.ModeSelection;
            if (IsAR) WebXRManager.Instance.ToggleAR();
        }

        public void SelectFallingMode() { SelectMode(CatchMode.Falling); }
        public void SelectRoomScanMode() { SelectMode(CatchMode.SurfaceScanDebug); }

        void SelectMode(CatchMode mode)
        {
            if (IsAR || arRequestUntil > 0) return;
            SelectedMode = mode;
            StartAR();
        }
        void BeginRoomScan()
        {
            ClearTargets();
            placementMarker.SetActive(false);
            Phase = GamePhase.Scanning;
            scanner.Begin(xrCamera.transform.parent);
        }

        void BeginCountdown()
        {
            ClearTargets();
            Score = Caught = Missed = Combo = spawned = 0;
            NewRecord = false;
            Remaining = roundDuration;
            Elapsed = 0;
            if (IsSurfaceMode) scanner.HideGeometry();
            lastCatch = -100;
            Phase = GamePhase.Countdown;
            lastCountdownSecond = 0;
            phaseTime = 0;
        }

        public Vector3 GetSpawnPosition(Vector3 playerPosition, float yawDegrees)
        {
            // Constant 3D distance, independent of floor height, camera tilt and rig origin.
            float distance = Mathf.Max(1, spawnDistance);
            float height = Mathf.Clamp(spawnHeightAboveCamera, .1f, distance * .5f);
            float radius = Mathf.Sqrt(distance * distance - height * height);
            float angle = yawDegrees * Mathf.Deg2Rad;
            return playerPosition + new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
        }

        void SpawnTarget()
        {
            Camera camera = ViewCamera;
            Vector3 playerPosition = camera.transform.position;
            Vector3 world = Vector3.zero;
            // Only the azimuth changes. Each new object starts at exactly the same
            // distance and eye-relative height. Already falling objects stay in world space.
            float heading = Mathf.Atan2(camera.transform.forward.x, camera.transform.forward.z) * Mathf.Rad2Deg;
            float halfHorizontalFov = Mathf.Atan(Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) * camera.aspect) * Mathf.Rad2Deg;
            float demoSpread = Mathf.Clamp(halfHorizontalFov - 9, 0, 24);
            for (int attempt = 0; attempt < 20; attempt++)
            {
                // Give the player a visible reference at the start of an AR round.
                // Later targets still surround the player on the full ring.
                float yaw = IsAR && spawned > 0 ? Random.Range(-180f, 180f) : heading + Random.Range(-demoSpread, demoSpread);
                world = GetSpawnPosition(playerPosition, yaw);
                bool overlaps = false;
                foreach (var other in targets)
                    if ((world - other.transform.position).sqrMagnitude < .14f) overlaps = true;
                if (!overlaps) break;
                if (attempt == 19) return;
            }
            var target = Instantiate(targetPrefab, world, Quaternion.identity, arena);
            bool gold = ++spawned % 5 == 0;
            target.Initialize(this, gold, GroundHeight, initialFallSpeed, fallAcceleration);
            targets.Add(target);
        }

        public void RegisterCatch(CatchTarget target, Vector2? screenPoint = null)
        {
            if (Phase != GamePhase.Playing || !targets.Remove(target)) return;
            Combo = Time.time - lastCatch < 1.8f ? Mathf.Min(Combo + 1, 5) : 1;
            lastCatch = Time.time;
            int points = (target.IsGold ? 25 : 10) * Combo;
            Caught++;
            if (IsSurfaceMode) Score = Caught;
            else Score += points;
            Vector3 projected = ViewCamera.WorldToScreenPoint(target.VisualBounds.center);
            bool special = IsSurfaceMode ? Caught == 5 || Caught == SurfaceCatchGoal : target.IsGold || Combo >= 3;
            hud.ShowCatchEffect(screenPoint ?? (projected.z > 0 ? (Vector2?)projected : null), IsSurfaceMode ? 1 : points, special);
            sounds?.Catch();
            if (IsSurfaceMode && Caught >= SurfaceCatchGoal) EndRound();
        }

        bool SpawnSurfaceTarget()
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                if (!scanner.TryGetRandomSurfacePoint(out Vector3 point, out Vector3 normal)) return false;
                float distance = Vector3.Distance(point, ViewCamera.transform.position);
                if (distance < .6f || distance > 10) continue;
                bool overlaps = false;
                foreach (var other in targets)
                    if (Vector3.Distance(other.SurfacePoint, point) < .35f) { overlaps = true; break; }
                if (overlaps) continue;
                var target = Instantiate(targetPrefab, point, Quaternion.identity, arena);
                target.InitializeSurface(this, point, normal);
                targets.Add(target);
                return true;
            }
            return false;
        }

        public void RegisterEscape(CatchTarget target)
        {
            if (!targets.Remove(target) || Phase != GamePhase.Playing) return;
            Missed++;
            Combo = 0;
        }

        void EndRound()
        {
            SaveRoundRecord();
            Phase = GamePhase.Result;
            sounds?.Finish();
            phaseTime = 0;
            ClearTargets();
        }

        void LoadRecords()
        {
            Best = Mathf.Max(0, PlayerPrefs.GetInt(BestScoreKey));
            BestSurfaceTime = Mathf.Max(0, PlayerPrefs.GetInt(BestSurfaceTimeKey));
        }

        void SaveRoundRecord()
        {
            NewRecord = false;
            if (IsSurfaceMode)
            {
                int time = CatchHud.ElapsedHundredths(Elapsed);
                if (Caught < SurfaceCatchGoal || time == 0 || (BestSurfaceTime > 0 && time >= BestSurfaceTime)) return;
                BestSurfaceTime = time;
                PlayerPrefs.SetInt(BestSurfaceTimeKey, time);
            }
            else
            {
                if (Score <= Best) return;
                Best = Score;
                PlayerPrefs.SetInt(BestScoreKey, Best);
            }
            NewRecord = true;
            PlayerPrefs.Save();
        }

        void ClearTargets()
        {
            foreach (var target in targets) if (target != null) Destroy(target.gameObject);
            targets.Clear();
        }

        void XRChanged(WebXRState state, int count, Rect left, Rect right)
        {
            arRequestUntil = 0;
            hud.SetModeButtonsEnabled(true);
            ClearTargets();
            scanner.End();
            phaseTime = 0;
            demoEnvironment.SetActive(state == WebXRState.NORMAL);
            placementMarker.SetActive(false);
            if (state == WebXRState.AR)
            {
                if (SelectedMode == CatchMode.SurfaceScanDebug) { BeginRoomScan(); return; }
                Phase = GamePhase.Placing;
                hasFloorSample = false;
                WebXRManager.Instance.StartViewerHitTest();
            }
            else
            {
                xrCamera.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                Phase = GamePhase.ModeSelection;
            }
        }

        void HitUpdated(WebXRHitPoseData data)
        {
            if (Phase != GamePhase.Placing) return;
            if (!data.available)
            {
                hasFloorSample = false;
                return;
            }
            var origin = xrCamera.transform.parent;
            Vector3 point = origin.TransformPoint(data.position);
            Vector3 normal = origin.TransformDirection(data.rotation * Vector3.up);
            if (normal.y < HorizontalNormal || point.y >= ViewCamera.transform.position.y)
            {
                hasFloorSample = false;
                return;
            }
            float now = Time.unscaledTime;
            if (!hasFloorSample || now - lastFloorSample >= FloorSampleTimeout ||
                Mathf.Abs(point.y - floorSampleHeight) > FloorHeightTolerance)
            {
                floorStableSince = now;
                floorSampleHeight = point.y;
            }
            floorPoint = point;
            lastFloorSample = now;
            hasFloorSample = true;
        }
        void VisibilityChanged(WebXRVisibilityState state) { visible = state == WebXRVisibilityState.VISIBLE; }
    }
}
