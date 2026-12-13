using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace WeatherTown
{
    /// <summary>
    /// Universal tactile reactivity across the entire miniature HDRP theatre (50+ props):
    /// - 9 hanging origami stars (pentatonic music-box keys + flash + pendulum sway)
    /// - 4 paper planes & 5 paper cranes (wing sway + paper rustle / wind chime)
    /// - 10 sky props (clouds, moon, sun, balloons, umbrellas -> Verlet rope impulse + sound)
    /// - 13 miniature buildings (non-destructive paper-craft elastic bounce + A01 shutter + D01 clock bell)
    /// - Festoon string light waves, paper forest wind gusts, chimney smoke puffs, firefly attraction, & puppet greetings.
    /// Runs in BOTH Free Sandbox Mode and Story Mode (deferring to active story beacons so story beats are never stolen).
    /// </summary>
    public class StageUniversalTouchReactor : MonoBehaviour
    {
        public int TotalReactionsTriggered { get; private set; }
        public string LastTouchedLabel { get; private set; } = string.Empty;

        private enum TargetKind
        {
            OrigamiStar,
            OrigamiPlane,
            OrigamiCrane,
            SkyProp,
            Building,
            Clocktower,
            A01Workshop,
            Puppet
        }

        private struct ReactiveTarget
        {
            public string id;
            public string label;
            public TargetKind kind;
            public Transform transform;
            public Vector3 stageCenterOffset;
            public Vector3 baseLocalScale;
            public float pickRadiusPx;
            public float xrTouchRadiusStage;
            public int noteIndex;
            public PhysicsHangingProp hangingProp;
            public PaperPuppetActor puppet;
            public float bounceTimer;
            public float cooldown;
        }

        private struct TouchRipple
        {
            public GameObject go;
            public Transform transform;
            public Material mat;
            public float timer;
            public float duration;
        }

        private Transform _stageRoot;
        private VRHandGestureRig _handRig;
        private TonightLetterStoryController _tonightStory;
        private HangingPaperOrnamentsMotion _ornamentsMotion;
        private AmbientStageLifeController _ambientLife;
        private FireflySwarmController _fireflySwarm;
        private TheatreLightingDirector _lightingDirector;
        private ProceduralAudioSynth _audioSynth;
        private WeatherTownStoryDirector _legacyStory;
        private LivingTownEcosystemController _ecosystem;
        private TownMiniGamesController _miniGames;

        private readonly List<ReactiveTarget> _targets = new List<ReactiveTarget>(48);
        private readonly TouchRipple[] _ripples = new TouchRipple[4];
        private Mesh _rippleMesh;
        private Material _rippleBaseMat;
        private int _nextRippleIdx;
        private float _freeClockHourDeg = 304.25f;
        private float _freeClockMinDeg = 51f;
        private float _swipeAmbientCooldown;
        private float _puppetLookTimer;
        private PaperPuppetActor _greetingPuppet;
        private bool _initialized;

        private void Awake()
        {
            _stageRoot = transform;
        }

        private void Start()
        {
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (_rippleMesh != null) Destroy(_rippleMesh);
            if (_rippleBaseMat != null) Destroy(_rippleBaseMat);
            for (int i = 0; i < _ripples.Length; i++)
            {
                if (_ripples[i].mat != null) Destroy(_ripples[i].mat);
                if (_ripples[i].go != null) Destroy(_ripples[i].go);
            }
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            if (_stageRoot == null) _stageRoot = transform;

            _handRig = GetComponent<VRHandGestureRig>();
            if (_handRig == null) _handRig = FindFirstObjectByType<VRHandGestureRig>();
            _tonightStory = GetComponent<TonightLetterStoryController>();
            if (_tonightStory == null) _tonightStory = FindFirstObjectByType<TonightLetterStoryController>();
            _ornamentsMotion = _stageRoot.GetComponentInChildren<HangingPaperOrnamentsMotion>(true);
            _ambientLife = FindFirstObjectByType<AmbientStageLifeController>();
            _fireflySwarm = _stageRoot.GetComponentInChildren<FireflySwarmController>(true);
            _lightingDirector = FindFirstObjectByType<TheatreLightingDirector>();
            _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            _legacyStory = FindFirstObjectByType<WeatherTownStoryDirector>();
            _ecosystem = _stageRoot.GetComponent<LivingTownEcosystemController>();
            if (_ecosystem == null) _ecosystem = _stageRoot.gameObject.AddComponent<LivingTownEcosystemController>();
            _ecosystem.EnsureInitialized();
            _miniGames = _stageRoot.GetComponent<TownMiniGamesController>();
            if (_miniGames == null) _miniGames = _stageRoot.gameObject.AddComponent<TownMiniGamesController>();
            _miniGames.EnsureInitialized();

            _targets.Clear();

            // 1. Register 9 Stars, 4 Paper Planes, 5 Paper Cranes
            if (_ornamentsMotion != null)
            {
                string[] ornNames = _ornamentsMotion.GetAllOrnamentNames();
                int starIdx = 0;
                for (int i = 0; i < ornNames.Length; i++)
                {
                    string n = ornNames[i];
                    if (string.IsNullOrEmpty(n)) continue;
                    Transform t = _ornamentsMotion.FindOrnamentTransform(n);
                    if (t == null) continue;

                    if (n.StartsWith("Star_", StringComparison.Ordinal))
                    {
                        _targets.Add(new ReactiveTarget
                        {
                            id = n,
                            label = $"折纸星 · 音阶 {starIdx + 1}",
                            kind = TargetKind.OrigamiStar,
                            transform = t,
                            baseLocalScale = t.localScale,
                            pickRadiusPx = 44f,
                            xrTouchRadiusStage = 1.25f,
                            noteIndex = starIdx % 8
                        });
                        starIdx++;
                    }
                    else if (n.StartsWith("PaperPlane_", StringComparison.Ordinal))
                    {
                        _targets.Add(new ReactiveTarget
                        {
                            id = n,
                            label = "悬吊纸飞机",
                            kind = TargetKind.OrigamiPlane,
                            transform = t,
                            baseLocalScale = t.localScale,
                            pickRadiusPx = 50f,
                            xrTouchRadiusStage = 1.45f,
                            noteIndex = 4
                        });
                    }
                    else if (n.StartsWith("PaperCrane_", StringComparison.Ordinal))
                    {
                        _targets.Add(new ReactiveTarget
                        {
                            id = n,
                            label = "折纸千纸鹤",
                            kind = TargetKind.OrigamiCrane,
                            transform = t,
                            baseLocalScale = t.localScale,
                            pickRadiusPx = 52f,
                            xrTouchRadiusStage = 1.50f,
                            noteIndex = 6
                        });
                    }
                }
            }

            // 2. Register all WeatherPropInteractable sky props (sun, moon, clouds, balloons, umbrellas)
            var skyProps = _stageRoot.GetComponentsInChildren<WeatherPropInteractable>(true);
            for (int i = 0; i < skyProps.Length; i++)
            {
                var wp = skyProps[i];
                if (wp == null) continue;
                wp.SetInteractive(true);
                string propName = !string.IsNullOrEmpty(wp.propId) ? wp.propId : wp.name;
                string niceLabel = "悬吊天顶道具";
                int note = 3;
                if (propName.Contains("Moon")) { niceLabel = "珍珠弯月"; note = 0; }
                else if (propName.Contains("Sun")) { niceLabel = "金太阳星盘"; note = 7; }
                else if (propName.Contains("Cloud")) { niceLabel = "剪纸雨云"; note = 2; }
                else if (propName.Contains("Balloon")) { niceLabel = "微型热气球"; note = 5; }
                else if (propName.Contains("Umbrella")) { niceLabel = "悬吊彩纸伞"; note = 6; }

                _targets.Add(new ReactiveTarget
                {
                    id = propName,
                    label = niceLabel,
                    kind = TargetKind.SkyProp,
                    transform = wp.transform,
                    baseLocalScale = wp.transform.localScale,
                    pickRadiusPx = 58f,
                    xrTouchRadiusStage = 1.65f,
                    noteIndex = note,
                    hangingProp = wp.GetComponent<PhysicsHangingProp>()
                });
            }

            // 3. Register all 13 miniature buildings (06a_Building_*, 06b_Building_*, 06c_Building_*)
            var allTransforms = _stageRoot.GetComponentsInChildren<Transform>(true);
            int bIdx = 0;
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform t = allTransforms[i];
                if (t == null) continue;
                string n = t.name;
                bool isBuilding = n.StartsWith("06a_Building_", StringComparison.Ordinal) ||
                                  n.StartsWith("06b_Building_", StringComparison.Ordinal) ||
                                  n.StartsWith("06c_Building_", StringComparison.Ordinal) ||
                                  n.StartsWith("RevealBld_", StringComparison.Ordinal);
                if (!isBuilding) continue;

                // Compute visual bounds center in stage-local space for accurate picking
                Vector3 centerWorld = t.position;
                var mrs = t.GetComponentsInChildren<MeshRenderer>(true);
                if (mrs.Length > 0)
                {
                    Bounds b = mrs[0].bounds;
                    for (int m = 1; m < mrs.Length; m++) b.Encapsulate(mrs[m].bounds);
                    centerWorld = b.center;
                }
                Vector3 centerStage = _stageRoot.InverseTransformPoint(centerWorld);
                Vector3 rootStage = _stageRoot.InverseTransformPoint(t.position);

                TargetKind bKind = TargetKind.Building;
                string bLabel = "纸艺小屋";
                if (n.Contains("A01")) { bKind = TargetKind.A01Workshop; bLabel = "A01 雨伞工坊"; }
                else if (n.Contains("D01")) { bKind = TargetKind.Clocktower; bLabel = "D01 小镇钟楼"; }

                _targets.Add(new ReactiveTarget
                {
                    id = n,
                    label = bLabel,
                    kind = bKind,
                    transform = t,
                    stageCenterOffset = centerStage - rootStage,
                    baseLocalScale = t.localScale,
                    pickRadiusPx = 54f,
                    xrTouchRadiusStage = 1.95f,
                    noteIndex = bIdx % 7
                });
                bIdx++;
            }

            // 4. Register Xiaoman & Xiaoxia puppets
            if (_legacyStory != null)
            {
                if (_legacyStory.xiaoman != null)
                {
                    _targets.Add(new ReactiveTarget
                    {
                        id = "Xiaoman",
                        label = "小满（伞匠）",
                        kind = TargetKind.Puppet,
                        transform = _legacyStory.xiaoman.transform,
                        stageCenterOffset = new Vector3(0f, 0.85f, 0f),
                        baseLocalScale = _legacyStory.xiaoman.transform.localScale,
                        pickRadiusPx = 46f,
                        xrTouchRadiusStage = 1.40f,
                        noteIndex = 2,
                        puppet = _legacyStory.xiaoman
                    });
                }
                if (_legacyStory.xiaoxia != null)
                {
                    _targets.Add(new ReactiveTarget
                    {
                        id = "Xiaoxia",
                        label = "小夏（旅人）",
                        kind = TargetKind.Puppet,
                        transform = _legacyStory.xiaoxia.transform,
                        stageCenterOffset = new Vector3(0f, 0.85f, 0f),
                        baseLocalScale = _legacyStory.xiaoxia.transform.localScale,
                        pickRadiusPx = 46f,
                        xrTouchRadiusStage = 1.40f,
                        noteIndex = 4,
                        puppet = _legacyStory.xiaoxia
                    });
                }
            }

            BuildTouchRipplePool();
            _initialized = true;
        }

        private void BuildTouchRipplePool()
        {
            if (_stageRoot == null) return;
            _rippleMesh = BuildThinRippleMesh();

            Material srcGlow = null;
            if (_ornamentsMotion != null)
            {
                Transform st = _ornamentsMotion.FindOrnamentTransform("Star_01");
                if (st != null) srcGlow = st.GetComponent<MeshRenderer>()?.sharedMaterial;
            }
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _rippleBaseMat = srcGlow != null ? new Material(srcGlow) : new Material(urpLit);
            _rippleBaseMat.name = "UniversalTouchRippleMat";
            if (_rippleBaseMat.HasProperty("_BaseColor"))
                _rippleBaseMat.SetColor("_BaseColor", new Color(1.00f, 0.90f, 0.56f, 1f));
            if (_rippleBaseMat.HasProperty("_EmissionColor"))
            {
                _rippleBaseMat.EnableKeyword("_EMISSION");
                _rippleBaseMat.SetColor("_EmissionColor", new Color(1.15f, 0.88f, 0.36f, 1f));
            }

            for (int i = 0; i < _ripples.Length; i++)
            {
                var go = new GameObject($"TouchRipple_{i}");
                go.transform.SetParent(_stageRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _rippleMesh;
                var mr = go.AddComponent<MeshRenderer>();
                Material matCopy = new Material(_rippleBaseMat);
                mr.sharedMaterial = matCopy;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                go.SetActive(false);

                _ripples[i] = new TouchRipple
                {
                    go = go,
                    transform = go.transform,
                    mat = matCopy,
                    timer = -1f,
                    duration = 0.42f
                };
            }
        }

        private void SpawnRipple(Vector3 stageLocalPos)
        {
            ref TouchRipple r = ref _ripples[_nextRippleIdx];
            _nextRippleIdx = (_nextRippleIdx + 1) % _ripples.Length;
            if (r.go == null) return;
            r.go.SetActive(true);
            r.transform.localPosition = stageLocalPos;
            r.transform.localRotation = Quaternion.Euler(UnityEngine.Random.Range(-18f, 18f), UnityEngine.Random.Range(0f, 180f), 0f);
            r.transform.localScale = Vector3.one * 0.18f;
            r.timer = 0f;
            r.duration = 0.42f;
        }

        private void Update()
        {
            if (!_initialized) EnsureInitialized();
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);

            UpdateBouncesAndRipples(dt);
            if (_swipeAmbientCooldown > 0f) _swipeAmbientCooldown -= dt;

            if (_puppetLookTimer > 0f)
            {
                _puppetLookTimer -= dt;
                if (_puppetLookTimer <= 0f && _greetingPuppet != null && !_greetingPuppet.IsMovingOnRoute)
                {
                    _greetingPuppet.motionState = PuppetMotionState.StandWatch;
                    _greetingPuppet = null;
                }
            }

            if (_handRig == null || !_handRig.IsHandActiveAndVisible) return;
            if (WeatherTownUserSettings.IsSettingsOpen || WeatherTownUserSettings.IsRebinding) return;

            // Wave / Swipe anywhere triggers festoon wave + paper forest wind gust + nearby hanging sway!
            if (_handRig.JustSwipedThisFrame && _swipeAmbientCooldown <= 0f)
            {
                _swipeAmbientCooldown = 0.45f;
                Vector3 hPos = _handRig.ActiveHandStageLocalPos;
                _ambientLife?.TriggerFestoonWave(hPos);
                _ambientLife?.TriggerForestWindGust(hPos, _handRig.LastSwipeDirStage);
                NudgeNearbyOrnaments(hPos, _handRig.LastSwipeDirStage);
                _audioSynth?.PlayPaperRustle(StageToWorld(hPos), 0.35f);
                TotalReactionsTriggered++;
            }

            // Defer pinch/poke if story controller is currently hovering an active story beacon
            if (_tonightStory != null && _tonightStory.IsStoryActive && _tonightStory.IsHoveringStoryBeacon)
            {
                return;
            }

            if (!_handRig.JustPinchedThisFrame) return;
            if (_handRig.IsGrabOccupied) return;
            if (XRSettings.isDeviceActive && _handRig.IsPointerOverVrMenu) return;
            if (!XRSettings.isDeviceActive && _handRig.IsPointerOverTopUi) return;

            if (_ecosystem != null && _ecosystem.TryHandleHandInteract(_handRig.ActiveHandStageLocalPos, _handRig.CurrentMouseScreenPos, XRSettings.isDeviceActive))
            {
                _handRig.SendHapticPulse(0.22f, 0.045f);
                LastTouchedLabel = _ecosystem.LastEcosystemEvent;
                TotalReactionsTriggered++;
                return;
            }

            int bestIdx = FindBestTargetForHand();
            if (bestIdx >= 0)
            {
                _handRig.SendHapticPulse(0.18f, 0.04f);
                FireTargetReaction(bestIdx);
            }
            else
            {
                // Even touching open stage air/rooftops triggers festoon wave + chimney puff + ripple!
                Vector3 hp = _handRig.ActiveHandStageLocalPos;
                _ambientLife?.TriggerFestoonWave(hp);
                _ambientLife?.TriggerChimneyPuff(hp);
                SpawnRipple(hp);
                _audioSynth?.PlayPluckNote(UnityEngine.Random.Range(0, 7), StageToWorld(hp), 0.32f);
                TotalReactionsTriggered++;
            }
        }

        private int FindBestTargetForHand()
        {
            Camera cam = Camera.main;
            Vector3 handStage = _handRig.ActiveHandStageLocalPos;
            Vector2 mPos = _handRig.CurrentMouseScreenPos;

            int bestIdx = -1;
            float bestScore = float.MaxValue;

            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                if (t.transform == null || t.cooldown > 0f) continue;
                Vector3 targetStagePos = GetTargetStagePos(t);

                if (XRSettings.isDeviceActive)
                {
                    float d3 = Vector3.Distance(handStage, targetStagePos);
                    if (d3 < t.xrTouchRadiusStage && d3 < bestScore)
                    {
                        bestScore = d3;
                        bestIdx = i;
                    }
                    else if (_handRig.TryAimNearStagePoint(targetStagePos, t.xrTouchRadiusStage, 7.5f, 8.5f))
                    {
                        float rayScore = 1.5f + d3 * 0.04f;
                        if (rayScore < bestScore)
                        {
                            bestScore = rayScore;
                            bestIdx = i;
                        }
                    }
                }
                else if (cam != null)
                {
                    Vector3 sp = cam.WorldToScreenPoint(StageToWorld(targetStagePos));
                    if (sp.z > 0.05f)
                    {
                        float dPx = Vector2.Distance(mPos, new Vector2(sp.x, sp.y));
                        // Prefer smaller foreground/overhead props over large background buildings
                        float kindBias = (t.kind == TargetKind.Building || t.kind == TargetKind.A01Workshop || t.kind == TargetKind.Clocktower) ? 14f : 0f;
                        if (dPx < t.pickRadiusPx && (dPx + kindBias) < bestScore)
                        {
                            bestScore = dPx + kindBias;
                            bestIdx = i;
                        }
                    }
                }
            }
            return bestIdx;
        }

        /// <summary>
        /// Direct physical hand collision callback from VRPhysicsHand (Left or Right hand touching hanging stars, cranes, planes, props, buildings, puppets).
        /// </summary>
        public bool TryPhysicalHandTouch(Vector3 handStagePos, Vector3 handVelStage)
        {
            if (!_initialized) return false;
            if (_tonightStory != null && _tonightStory.IsStoryActive && _tonightStory.IsHoveringStoryBeacon) return false;

            int bestIdx = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                if (t.transform == null || !t.transform.gameObject.activeInHierarchy || t.cooldown > 0f) continue;
                Vector3 tp = GetTargetStagePos(t);
                float hitRad = (t.kind == TargetKind.Building || t.kind == TargetKind.A01Workshop || t.kind == TargetKind.Clocktower) ? 1.15f : 0.95f;
                float d = Vector3.Distance(handStagePos, tp);
                if (d < hitRad && d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                FireTargetReaction(bestIdx);
                return true;
            }
            return false;
        }

        private void FireTargetReaction(int idx)
        {
            var t = _targets[idx];
            bool isArchitecture = t.kind == TargetKind.Building || t.kind == TargetKind.A01Workshop || t.kind == TargetKind.Clocktower;
            t.cooldown = isArchitecture ? 1.25f : 0.30f;
            Vector3 posStage = GetTargetStagePos(t);
            Vector3 posWorld = StageToWorld(posStage);
            LastTouchedLabel = t.label;
            TotalReactionsTriggered++;
            if (!isArchitecture) SpawnRipple(posStage);

            bool storyActive = _tonightStory != null && _tonightStory.IsStoryActive;

            switch (t.kind)
            {
                case TargetKind.OrigamiStar:
                    _ornamentsMotion?.AddOrnamentImpulse(t.id, 18f, 32f, 0.34f);
                    _audioSynth?.PlayPluckNote(t.noteIndex, posWorld, 0.56f);
                    _miniGames?.TryHandleStarTap(t.id);
                    break;

                case TargetKind.OrigamiPlane:
                    _ornamentsMotion?.AddOrnamentImpulse(t.id, 26f, 40f, 0.22f);
                    _audioSynth?.PlayPaperRustle(posWorld, 0.52f);
                    _audioSynth?.PlayPluckNote(4, posWorld, 0.42f);
                    break;

                case TargetKind.OrigamiCrane:
                    _ornamentsMotion?.AddOrnamentImpulse(t.id, 22f, 48f, 0.24f);
                    _audioSynth?.PlayPaperRustle(posWorld, 0.44f);
                    _audioSynth?.PlayPluckNote(6, posWorld, 0.46f);
                    break;

                case TargetKind.SkyProp:
                    t.hangingProp?.AddTouchImpulse(new Vector3(UnityEngine.Random.Range(-1.8f, 1.8f), 0.4f, UnityEngine.Random.Range(-1.2f, 1.2f)));
                    _audioSynth?.PlayPluckNote(t.noteIndex, posWorld, 0.50f);
                    if (t.id.Contains("Cloud")) _audioSynth?.PlayPaperRustle(posWorld, 0.48f);
                    if (t.id.Contains("Moon")) _miniGames?.TryHandleStarTap(t.id);
                    break;

                case TargetKind.A01Workshop:
                    if (!storyActive && _lightingDirector != null)
                    {
                        _lightingDirector.SetA01ShutterClosed(!_lightingDirector.IsA01ShutterClosed, false);
                    }
                    _ambientLife?.TriggerChimneyPuff(posStage);
                    _audioSynth?.PlayPaperRustle(posWorld, 0.36f);
                    _audioSynth?.PlayPluckNote(1, posWorld, 0.38f);
                    break;

                case TargetKind.Clocktower:
                    if (!storyActive && _lightingDirector != null)
                    {
                        _freeClockHourDeg = (_freeClockHourDeg + 30f) % 360f;
                        _freeClockMinDeg = (_freeClockMinDeg + 60f) % 360f;
                        _lightingDirector.UpdateClockHands(_freeClockHourDeg, _freeClockMinDeg);
                    }
                    _audioSynth?.PlayClockBell(posWorld, 0.60f);
                    break;

                case TargetKind.Building:
                    _ambientLife?.TriggerChimneyPuff(posStage);
                    _ambientLife?.TriggerFestoonWave(posStage);
                    _audioSynth?.PlayPluckNote(t.noteIndex, posWorld, 0.34f);
                    break;

                case TargetKind.Puppet:
                    t.bounceTimer = 0.45f;
                    if (t.puppet != null && !t.puppet.IsMovingOnRoute && !storyActive)
                    {
                        t.puppet.motionState = PuppetMotionState.LookUp;
                        _greetingPuppet = t.puppet;
                        _puppetLookTimer = 1.4f;
                    }
                    _audioSynth?.PlayPluckNote(t.noteIndex, posWorld, 0.52f);
                    _audioSynth?.PlayPluckNote((t.noteIndex + 2) % 8, posWorld, 0.45f);
                    break;
            }

            _targets[idx] = t;
        }

        private void NudgeNearbyOrnaments(Vector3 handStagePos, Vector3 swipeDir)
        {
            float sign = swipeDir.x >= 0f ? 1f : -1f;
            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                if (t.transform == null) continue;
                float d = Vector3.Distance(GetTargetStagePos(t), handStagePos);
                if (d > 6.5f) continue;

                if (t.kind == TargetKind.OrigamiStar || t.kind == TargetKind.OrigamiPlane || t.kind == TargetKind.OrigamiCrane)
                {
                    _ornamentsMotion?.AddOrnamentImpulse(t.id, sign * 22f, sign * 35f, 0.18f);
                }
                else if (t.kind == TargetKind.SkyProp)
                {
                    t.hangingProp?.AddTouchImpulse(new Vector3(sign * 2.4f, 0.35f, 0.4f));
                }
            }
        }

        private void UpdateBouncesAndRipples(float dt)
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                bool dirty = false;
                if (t.cooldown > 0f)
                {
                    t.cooldown = Mathf.Max(0f, t.cooldown - dt);
                    dirty = true;
                }
                if (t.bounceTimer > 0f && t.transform != null && t.kind == TargetKind.Puppet)
                {
                    t.bounceTimer = Mathf.Max(0f, t.bounceTimer - dt);
                    float u = 1f - (t.bounceTimer / 0.45f);
                    float elastic = Mathf.Sin(u * Mathf.PI * 2.5f) * Mathf.Exp(-4.2f * u);
                    float amp = 0.045f;
                    Vector3 sc = t.baseLocalScale;
                    if (sc.x > 0.1f && sc.y > 0.1f && sc.z > 0.1f)
                    {
                        t.transform.localScale = t.bounceTimer <= 0.001f
                            ? sc
                            : new Vector3(sc.x * (1f - elastic * amp * 0.4f), sc.y * (1f + elastic * amp), sc.z * (1f - elastic * amp * 0.4f));
                    }
                    dirty = true;
                }
                if (dirty) _targets[i] = t;
            }

            for (int i = 0; i < _ripples.Length; i++)
            {
                ref TouchRipple r = ref _ripples[i];
                if (r.timer < 0f || r.go == null) continue;
                r.timer += dt;
                float u = Mathf.Clamp01(r.timer / Mathf.Max(0.05f, r.duration));
                if (u >= 1f)
                {
                    r.timer = -1f;
                    r.go.SetActive(false);
                }
                else
                {
                    float s = Mathf.Lerp(0.18f, 0.92f, 1f - (1f - u) * (1f - u));
                    r.transform.localScale = Vector3.one * s;
                    if (r.mat != null && r.mat.HasProperty("_EmissionColor"))
                    {
                        float fade = (1f - u) * (1f - u);
                        r.mat.SetColor("_EmissionColor", new Color(1.15f, 0.88f, 0.36f, 1f) * fade);
                    }
                }
            }
        }

        /// <summary>
        /// Deterministic audit hook to verify universal touch reactivity across non-story props.
        /// </summary>
        public bool SimulateTouchAtTargetName(string targetName)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(targetName)) return false;

            if (targetName == "Festoon")
            {
                _ambientLife?.TriggerFestoonWave(new Vector3(0f, 5.5f, -3.0f));
                TotalReactionsTriggered++;
                return true;
            }
            if (targetName == "Fireflies")
            {
                _fireflySwarm?.SetHandAttractor(true, new Vector3(0f, 3.5f, -4.0f), Vector3.right * 1.5f, false);
                _fireflySwarm?.TickSimulation(Time.time + 0.25f);
                bool ok = _fireflySwarm != null && _fireflySwarm.LastAttractedCount > 0;
                if (ok) TotalReactionsTriggered++;
                return ok;
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                if (_targets[i].id.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    FireTargetReaction(i);
                    return true;
                }
            }
            return false;
        }

        private Vector3 GetTargetStagePos(in ReactiveTarget t)
        {
            if (t.transform == null || _stageRoot == null) return Vector3.zero;
            return _stageRoot.InverseTransformPoint(t.transform.position) + t.stageCenterOffset;
        }

        private Vector3 StageToWorld(Vector3 stagePos)
        {
            return _stageRoot != null ? _stageRoot.TransformPoint(stagePos) : stagePos;
        }

        private static Mesh BuildThinRippleMesh()
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            const float majorR = 0.55f;
            const float minorR = 0.022f;
            const int segM = 28;
            const int segm = 6;
            for (int i = 0; i <= segM; i++)
            {
                float u = (float)i / segM * Mathf.PI * 2f;
                float cu = Mathf.Cos(u), su = Mathf.Sin(u);
                for (int j = 0; j <= segm; j++)
                {
                    float v = (float)j / segm * Mathf.PI * 2f;
                    float cv = Mathf.Cos(v), sv = Mathf.Sin(v);
                    float r = majorR + minorR * cv;
                    verts.Add(new Vector3(r * cu, minorR * sv, r * su));
                    norms.Add(new Vector3(cv * cu, sv, cv * su).normalized);
                }
            }
            int stride = segm + 1;
            for (int i = 0; i < segM; i++)
            {
                for (int j = 0; j < segm; j++)
                {
                    int a = i * stride + j;
                    int b = (i + 1) * stride + j;
                    int c = (i + 1) * stride + (j + 1);
                    int d = i * stride + (j + 1);
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(a); tris.Add(c); tris.Add(d);
                }
            }
            var mesh = new Mesh { name = "UniversalTouchRippleRing" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
