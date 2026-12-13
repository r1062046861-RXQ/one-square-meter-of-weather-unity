using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeatherTown
{
    /// <summary>
    /// Progressively reveals the miniature theatre town in 12 smooth story-driven micro-layers (Layer 0..11):
    ///   Layer 0: Empty stage (closed red curtain -> parting -> Xiaoman & Xiaoxia enter from wings)
    ///   Layer 1: ONLY A01 Umbrella Workshop (+ indoor props/shutter/candle) & Pearl Crescent Moon (1 building)
    ///   Layer 2: West neighbors A02, A03 & S1 west stairs (3 buildings)
    ///   Layer 3: Craft Delivery twin studios B01 Red Art Studio + C01 Paper Workshop + S2 stairs & props (5 buildings)
    ///   Layer 4: Central Market front shops B04, B02 + streetlamps & blue-hour micro-props (7 buildings)
    ///   Layer 5: Central Market B03 + warm street festoons, chimney wisps & fireflies (8 buildings; back skyline still open!)
    ///   Layer 6: Upper Clock terrace + Midnight Clocktower D01 (+ dial/hands) + 3 West Rain Clouds (9 buildings)
    ///   Layer 7: D02 side house + 3 Hanging Umbrellas + Sky Fly-Bars + Glowing Stars/Paper Planes/Cranes (10 buildings)
    ///   Layer 8: Golden Sun Astrolabe + West/East Balloons + Sky Ambient Props + Front Rim cutout bushes (10 buildings)
    ///   Layer 9: East Mid Terrace + East Alley C02 + S3/S4 stairs + BR1 Timber Arch Bridge & bridge lamps (11 buildings)
    ///   Layer 10: High Farewell Terraces A04, C03 + S5/S6/BR2 + High terrace props (13 buildings)
    ///   Layer 11: Full Cutout Paper Mountain Forest Panorama Finale (13/13 buildings + forest)
    /// </summary>
    public class StageProgressiveRevealController : MonoBehaviour
    {
        public const int MaxLayer = 11;

        private enum RevealMotionKind
        {
            PopUpGround,   // ScaleY 0.015 -> 1.0 from ground base pivot (never pokes under stage table!)
            FlyDownSky,    // Descend smoothly from +7.5 stage units overhead
            ScaleInProp,   // Scale 0.01 -> 1.0 without touching position/rotation (safe for WeatherPropInteractable & PhysicsHangingProp)
            ParticlesOnly  // Stop/clear while hidden, play once revealed (also toggles renderers)
        }

        private class RevealItem
        {
            public Transform transform;
            public int layer;
            public float delaySec;
            public float durationSec;
            public RevealMotionKind kind;
            public Vector3 origLocalPos;
            public Vector3 origLocalScale;
            public Vector3 basePivotLocal; // Exact mesh bottom-center in item local space (prevents wall clipping & sub-terrace rising!)
            public bool hasBasePivot;
            public Transform bearing;
            public Vector3 bearingPoint;
            public Vector3 originalBearingInParent;
            public Renderer[] renderers;
            public bool[] origRendererEnabled;
            public Collider[] colliders;
            public bool[] origColliderEnabled;
            public ParticleSystem[] particles;
            public float[] origParticleRates;
            public bool isBuildingMesh;
            public float progress01 = 1f;
        }

        private struct GatedLight
        {
            public Light light;
            public int layer;
            public bool origEnabled;
        }

        private Transform _stageRoot;
        private ProceduralAudioSynth _audioSynth;
        private readonly List<RevealItem> _items = new List<RevealItem>(128);
        private readonly HashSet<Transform> _registeredSet = new HashSet<Transform>();
        private readonly List<GatedLight> _gatedLights = new List<GatedLight>(48);
        private readonly HashSet<Light> _registeredLights = new HashSet<Light>();
        private readonly Dictionary<string, Transform> _nameCache = new Dictionary<string, Transform>(512);
        private readonly List<Transform> _allStageTransforms = new List<Transform>(512);
        private bool _latePropsSyncedOnce;

        private int _unlockedLayer = MaxLayer;
        private readonly float[] _layerTimers = new float[MaxLayer + 1];
        private readonly bool[] _layerAnimating = new bool[MaxLayer + 1];
        private bool _initialized;

        public int UnlockedWave => _unlockedLayer;

        public bool IsLayerFullyRevealed(int layer)
        {
            if (!_initialized) return true;
            int clamped = Mathf.Clamp(layer, 0, MaxLayer);
            if (clamped == 0) return true;
            return _unlockedLayer >= clamped && !_layerAnimating[clamped];
        }

        public void Initialize(Transform stageRoot)
        {
            if (_initialized || stageRoot == null) return;
            _stageRoot = stageRoot;
            _audioSynth = FindFirstObjectByType<ProceduralAudioSynth>();
            _initialized = true;

            _items.Clear();
            _registeredSet.Clear();
            _gatedLights.Clear();
            _registeredLights.Clear();
            RebuildTransformCache();

            RegisterAllKnownStageItems();
            RegisterAllTownLights();
        }

        private void RebuildTransformCache()
        {
            _nameCache.Clear();
            _allStageTransforms.Clear();
            if (_stageRoot == null) return;
            _stageRoot.GetComponentsInChildren(true, _allStageTransforms);
            for (int i = 0; i < _allStageTransforms.Count; i++)
            {
                Transform t = _allStageTransforms[i];
                if (t != null && !_nameCache.ContainsKey(t.name))
                    _nameCache[t.name] = t;
            }
        }

        private void RegisterAllKnownStageItems()
        {
            if (_stageRoot == null) return;

            // ===== Layer 1: A01 Umbrella Workshop + Indoor Props + Pearl Crescent Moon (1 building) =====
            RegisterByName("06a_Building_A01_UmbrellaWorkshop", 1, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_A01", 1, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_A01", 1, 0.85f, 1.2f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("V25_A01_PaperShutter_Front", 1, 0.45f, 1.4f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("V25_A01_PaperShutter_Pivot", 1, 0.45f, 1.4f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("A01_ExteriorShutterLampCord", 1, 0.95f, 1.0f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("A01_DeskCandle", 1, 1.15f, 1.0f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("ChimneyWisp_A01", 1, 1.95f, 2.6f, RevealMotionKind.ParticlesOnly, isBuilding: false);
            if (!RegisterByName("Pivot_12e_Sky_Crescent_Moon", 1, 0.75f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false))
            {
                RegisterByName("12e_Sky_Crescent_Moon", 1, 0.75f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false);
            }

            // ===== Layer 2: West Neighbors A02, A03 (+2 = 3 buildings; S1 deferred to Layer 3 alongside B01!) =====
            RegisterByName("RevealBld_A02", 2, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_A02", 2, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealBld_A03", 2, 0.35f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_A03", 2, 0.35f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);

            // ===== Layer 3: Craft Delivery Twin Studios B01 Red Art Studio + C01 Paper Workshop + S1 Stairs (+2 = 5 buildings) =====
            // Exact matched edge timing eliminates coplanar Z-fighting flicker; interior props wait until walls finish rising!
            RegisterByName("RevealBld_B01", 3, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_B01", 3, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("06b_Building_C01_PaperWorkshop", 3, 0.35f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_C01", 3, 0.35f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealRoute_S1", 3, 0.20f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_B01_C01", 3, 1.45f, 0.95f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("V25_CraftProps_And_Shutter", 3, 1.45f, 0.95f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("C01_CurledPaperPages", 3, 1.55f, 0.90f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("ChimneyWisp_C01", 3, 2.25f, 2.4f, RevealMotionKind.ParticlesOnly, isBuilding: false);

            // ===== Layer 4: Central Market Front Shops B04, B02 + Low Ground-Level Street Props (+2 = 7 buildings; back skyline still open!) =====
            RegisterByName("RevealBld_B04", 4, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_B04", 4, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealBld_B02", 4, 0.30f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_B02", 4, 0.30f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            if (!RegisterByName("RevealProps_Streets_Low", 4, 0.85f, 1.3f, RevealMotionKind.ScaleInProp, isBuilding: false))
                RegisterByName("RevealProps_Streets", 4, 0.85f, 1.3f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterMicroPropsByElevation("HDRP_BlueHourMicroProps");

            // ===== Layer 5: Central Market B03 + Ground-Level Warm Street Festoons, Overhead Wires, Chimney Smoke & Fireflies (+1 = 8 buildings) =====
            RegisterByName("RevealBld_B03", 5, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_B03", 5, 0.00f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("OverheadWires", 5, 0.45f, 1.4f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterFestoonsByAttachment();
            // Progressive firefly swarm starts gently from Layer 1 (Prologue) and expands smoothly across Layers 1..11
            RegisterByName("Stage_TheatreFireflies", 1, 0.35f, 1.1f, RevealMotionKind.ParticlesOnly, isBuilding: false);
            RegisterByName("Stage_LivingTownEcosystem", 5, 0.55f, 1.5f, RevealMotionKind.ScaleInProp, isBuilding: false);

            // ===== Layer 6: Upper Clock Terrace + S2 Stairs + Midnight Clocktower D01 + UpperClock Props + 3 West Rain Clouds (+1 = 9 buildings) =====
            RegisterByName("RevealTerrace_UpperClock", 6, 0.00f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("ClockPlaza_ContinuousWetSlate", 6, 0.02f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealRoute_S2", 6, 0.14f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_UpperClock", 6, 0.26f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            for (int r = 20; r <= 24; r++) RegisterByName($"WetAmberRefl_{r:D2}", 6, 0.25f, 1.2f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("06c_Building_D01_ClockTower", 6, 0.18f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_D01", 6, 0.18f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("D01_ClockHands", 6, 0.35f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("D01_InteractiveClockDial", 6, 0.55f, 1.4f, RevealMotionKind.ScaleInProp, isBuilding: false);
            string[] rainCloudPivots = { "Pivot_12a_Sky_Cloud_West1", "Pivot_12b_Sky_Cloud_West2", "Pivot_12c_Sky_Cloud_West3" };
            for (int i = 0; i < rainCloudPivots.Length; i++)
            {
                RegisterByName(rainCloudPivots[i], 6, 0.22f + i * 0.14f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false);
            }

            // ===== Layer 7: D02 Side House + 3 Hanging Umbrellas + Sky Fly-Bars & Origami Stars/Planes/Cranes (+1 = 10 buildings) =====
            RegisterByName("RevealBld_D02", 7, 0.00f, 1.8f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_D02", 7, 0.00f, 1.8f, RevealMotionKind.PopUpGround, isBuilding: false);
            string[] skyUmbrellaPivots = { "Pivot_12h_Sky_Umbrella_1", "Pivot_12i_Sky_Umbrella_2", "Pivot_12j_Sky_Umbrella_3" };
            for (int i = 0; i < skyUmbrellaPivots.Length; i++)
            {
                RegisterByName(skyUmbrellaPivots[i], 7, 0.15f + i * 0.14f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false);
            }
            RegisterByName("11_Sky_FlyBars_Static", 7, 0.10f, 1.9f, RevealMotionKind.FlyDownSky, isBuilding: false);
            RegisterByName("Stage_HangingOrigamiOrnaments", 7, 0.28f, 2.1f, RevealMotionKind.FlyDownSky, isBuilding: false);
            RegisterByName("Stage_TownMiniGames", 7, 0.40f, 1.4f, RevealMotionKind.ScaleInProp, isBuilding: false);

            // ===== Layer 8: Golden Sun Astrolabe + West/East Balloons + Front Rim Cutout Bushes (10 buildings) =====
            string[] sunSkyPivots = { "Pivot_12d_Sky_Sun_Astrolabe", "Pivot_12f_Sky_Balloon_West", "Pivot_12g_Sky_Balloon_East", "12k_Sky_Ambient_Props" };
            for (int i = 0; i < sunSkyPivots.Length; i++)
            {
                RegisterByName(sunSkyPivots[i], 8, 0.12f + i * 0.14f, 1.6f, RevealMotionKind.ScaleInProp, isBuilding: false);
            }
            RegisterByName("RevealScenery_FrontRim", 8, 0.25f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealTerrace_FrontCurb", 8, 0.15f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealEdge_FrontRim", 8, 0.28f, 1.7f, RevealMotionKind.PopUpGround, isBuilding: false);

            // ===== Layer 9: East Mid Terrace + East Alley C02 + S3/S4 Stairs + BR1 Timber Arch Bridge & Bridge Lamps (+1 = 11 buildings) =====
            RegisterByName("RevealTerrace_EastMid", 9, 0.00f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("EastMid_ContinuousWetSlate", 9, 0.02f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("WetAmberRefl_19", 9, 0.25f, 1.2f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("RevealBld_C02", 9, 0.18f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_C02", 9, 0.18f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_EastMid", 9, 0.26f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealRoute_EastAndBridge", 9, 0.30f, 1.8f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("BR1_BridgeWarmLamps", 9, 0.55f, 1.4f, RevealMotionKind.ScaleInProp, isBuilding: false);

            // ===== Layer 10: High Farewell Terraces A04, C03 + S5/S6/BR2 + High Props (+2 = 13 buildings) =====
            RegisterByName("RevealTerrace_HighFarewell", 10, 0.00f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("WestHigh_ContinuousWetSlate", 10, 0.02f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("WetAmberRefl_25", 10, 0.25f, 1.2f, RevealMotionKind.ScaleInProp, isBuilding: false);
            RegisterByName("RevealBld_A04", 10, 0.18f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_A04", 10, 0.18f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealBld_C03", 10, 0.40f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: true);
            RegisterByName("RevealEdge_C03", 10, 0.40f, 1.9f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealRoute_HighTerraces", 10, 0.45f, 1.8f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_ClockAndHigh", 10, 0.50f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealProps_HighExtra", 10, 0.52f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);

            // ===== Layer 11: Full Cutout Paper Mountain Forest Panorama Finale (13/13 buildings + forest) =====
            RegisterByName("RevealScenery_BackForest", 11, 0.00f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("RevealEdge_BackForest", 11, 0.05f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("Stage_PaperForest_Backdrop", 11, 0.20f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: false);
            RegisterByName("WeatherTown_v25_CrossCardScenery", 11, 0.35f, 2.0f, RevealMotionKind.PopUpGround, isBuilding: false);
            // Backdrop already owns the far cards. Avoid nested double scaling.
            if (!_nameCache.ContainsKey("Stage_PaperForest_Backdrop"))
                RegisterByPrefix("PaperForestFar_", 11, 0.40f, 1.9f, RevealMotionKind.PopUpGround);

            // Catch any unsplit fallback edge children under V26_PaperCutEdges so zero stray outlines float
            Transform cutEdges = FindChildByName(_stageRoot, "V26_PaperCutEdges");
            if (cutEdges != null)
            {
                foreach (var mr in cutEdges.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || !mr.enabled) continue;
                    Transform tf = mr.transform;
                    if (_registeredSet.Contains(tf)) continue;
                    string cn = tf.name;
                    int lay = 4;
                    if (cn.IndexOf("A01", StringComparison.OrdinalIgnoreCase) >= 0) lay = 1;
                    else if (cn.IndexOf("A02", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("A03", StringComparison.OrdinalIgnoreCase) >= 0) lay = 2;
                    else if (cn.IndexOf("B01", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("C01", StringComparison.OrdinalIgnoreCase) >= 0) lay = 3;
                    else if (cn.IndexOf("B03", StringComparison.OrdinalIgnoreCase) >= 0) lay = 5;
                    else if (cn.IndexOf("D01", StringComparison.OrdinalIgnoreCase) >= 0) lay = 6;
                    else if (cn.IndexOf("D02", StringComparison.OrdinalIgnoreCase) >= 0) lay = 7;
                    else if (cn.IndexOf("C02", StringComparison.OrdinalIgnoreCase) >= 0) lay = 9;
                    else if (cn.IndexOf("A04", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("C03", StringComparison.OrdinalIgnoreCase) >= 0) lay = 10;
                    else if (cn.IndexOf("Scenery", StringComparison.OrdinalIgnoreCase) >= 0 || cn.IndexOf("Forest", StringComparison.OrdinalIgnoreCase) >= 0) lay = 11;
                    RegisterTransform(tf, lay, 0.15f, 1.8f, RevealMotionKind.PopUpGround, isBuilding: false);
                }
            }
        }

        private void RegisterAllTownLights()
        {
            if (_stageRoot == null) return;
            foreach (var l in _stageRoot.GetComponentsInChildren<Light>(true))
            {
                if (l == null || _registeredLights.Contains(l)) continue;
                string ln = l.name;

                // Deny-list: never gate theatre shell, top spotlight pools, curtain wash, or runtime story hero lights
                if (ln.StartsWith("Spot_Pool_", StringComparison.Ordinal) ||
                    ln.StartsWith("Spot_OpeningRedCurtain", StringComparison.Ordinal) ||
                    ln.StartsWith("Point_PaperPlane", StringComparison.Ordinal) ||
                    ln.Contains("CurtainGraze") ||
                    ln.Contains("Footlight") ||
                    ln.Contains("Hall") ||
                    ln.Contains("Aud") ||
                    ln.Contains("Proscenium") ||
                    ln.Contains("House") ||
                    l.type == LightType.Directional)
                {
                    continue;
                }

                int layer = 4; // Default central street & market lights to Layer 4
                if (ln.Contains("A01") || ln.Contains("WorkshopWest") || ln.Contains("Moon"))
                {
                    layer = 1;
                }
                else if (ln.Contains("B01") || ln.Contains("C01"))
                {
                    layer = 3;
                }
                else if (ln.Contains("D01") || ln.Contains("Clock") || ln.Contains("Cloud"))
                {
                    layer = 6;
                }
                else if (ln.Contains("Sun") || ln.Contains("FinaleUmbrella"))
                {
                    layer = 8;
                }
                else if (ln.Contains("Bridge"))
                {
                    layer = 9;
                }

                _registeredLights.Add(l);
                _gatedLights.Add(new GatedLight { light = l, layer = layer, origEnabled = l.enabled });
            }
        }

        private void EnsureLateRuntimePropsRegistered()
        {
            bool hasEco = _nameCache.ContainsKey("Stage_LivingTownEcosystem");
            bool hasMg = _nameCache.ContainsKey("Stage_TownMiniGames");
            if (_latePropsSyncedOnce && hasEco && hasMg) return;
            _latePropsSyncedOnce = true;
            RebuildTransformCache();
            int prevItems = _items.Count;
            int prevLights = _gatedLights.Count;
            RegisterAllKnownStageItems();
            RegisterAllTownLights();

            if (_items.Count > prevItems)
            {
                for (int i = prevItems; i < _items.Count; i++)
                {
                    float p = _items[i].layer <= _unlockedLayer ? 1f : 0f;
                    ApplyItemProgress(_items[i], p);
                }
            }
            if (_gatedLights.Count > prevLights)
            {
                UpdateGatedLights();
            }
        }

        private bool RegisterByName(string objName, int layer, float delay, float duration, RevealMotionKind kind, bool isBuilding)
        {
            if (!_nameCache.TryGetValue(objName, out Transform tf) || tf == null) return false;
            RegisterTransform(tf, layer, delay, duration, kind, isBuilding);
            return true;
        }

        private void RegisterByPrefix(string prefix, int layer, float delay, float duration, RevealMotionKind kind)
        {
            int idx = 0;
            for (int i = 0; i < _allStageTransforms.Count; i++)
            {
                Transform tf = _allStageTransforms[i];
                if (tf == null || !tf.name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                RegisterTransform(tf, layer, delay + idx * 0.04f, duration, kind, isBuilding: false);
                idx++;
            }
        }

        private void RegisterMicroPropsByElevation(string containerName)
        {
            if (!_nameCache.TryGetValue(containerName, out Transform root) || root == null) return;
            if (root.childCount == 0)
            {
                RegisterTransform(root, 4, 0.45f, 1.6f, RevealMotionKind.PopUpGround, isBuilding: false);
                return;
            }
            for (int i = 0; i < root.childCount; i++)
            {
                Transform ch = root.GetChild(i);
                if (ch == null) continue;
                Vector3 stagePos = _stageRoot != null ? _stageRoot.InverseTransformPoint(ch.position) : ch.localPosition;
                int lay = 4;
                if (stagePos.y >= 3.55f) lay = 10;
                else if (stagePos.y >= 2.15f) lay = 6;
                else if (stagePos.y >= 0.85f && stagePos.x > 3.5f) lay = 9;
                else if (stagePos.y >= 0.85f && stagePos.x < -3.0f && stagePos.z > -1.0f) lay = 3;
                RegisterTransform(ch, lay, 0.35f + (i % 5) * 0.04f, 1.5f, RevealMotionKind.PopUpGround, isBuilding: false);
            }
        }

        private void RegisterFestoonsByAttachment()
        {
            int idx = 0;
            for (int i = 0; i < _allStageTransforms.Count; i++)
            {
                Transform tf = _allStageTransforms[i];
                if (tf == null || !tf.name.StartsWith("CatenaryFestoon_", StringComparison.Ordinal)) continue;
                int lay = 5;
                var mr = tf.GetComponentInChildren<Renderer>(true);
                if (mr != null && _stageRoot != null)
                {
                    Vector3 cStage = _stageRoot.InverseTransformPoint(mr.bounds.center);
                    Vector3 maxStage = _stageRoot.InverseTransformPoint(mr.bounds.max);
                    if (maxStage.y > 5.8f || cStage.z > 4.2f) lay = 6;
                    else if (cStage.x > 4.8f && cStage.z > -3.5f) lay = 9;
                }
                RegisterTransform(tf, lay, 0.30f + idx * 0.04f, 1.5f, RevealMotionKind.ScaleInProp, isBuilding: false);
                idx++;
            }
        }

        private void RegisterTransform(Transform tf, int layer, float delay, float duration, RevealMotionKind kind, bool isBuilding)
        {
            if (tf == null || _registeredSet.Contains(tf)) return;
            _registeredSet.Add(tf);

            var renderers = tf.GetComponentsInChildren<Renderer>(true);
            var origR = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) origR[i] = renderers[i] != null && renderers[i].enabled;

            var colliders = tf.GetComponentsInChildren<Collider>(true);
            var origC = new bool[colliders.Length];
            for (int i = 0; i < colliders.Length; i++) origC[i] = colliders[i] != null && colliders[i].enabled;

            var particles = tf.GetComponentsInChildren<ParticleSystem>(true);
            var origRates = new float[particles.Length];
            for (int i = 0; i < particles.Length; i++)
            {
                origRates[i] = particles[i] != null ? Mathf.Max(0.5f, particles[i].emission.rateOverTimeMultiplier) : 1f;
            }

            // Compute exact local-space mesh bottom-center pivot so PopUpGround scales strictly from each building's own base
            // (eliminates horizontal wall-clipping & prevents elevated buildings from rising through lower roofs!)
            Vector3 basePivotLocal = Vector3.zero;
            bool hasBasePivot = false;
            var mfs = tf.GetComponentsInChildren<MeshFilter>(true);
            Bounds localAcc = new Bounds();
            for (int i = 0; i < mfs.Length; i++)
            {
                MeshFilter mf = mfs[i];
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 toItemLocal = tf.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 pt = toItemLocal.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!hasBasePivot) { localAcc = new Bounds(pt, Vector3.zero); hasBasePivot = true; }
                    else localAcc.Encapsulate(pt);
                }
            }
            if (hasBasePivot)
            {
                basePivotLocal = new Vector3(localAcc.center.x, localAcc.min.y, localAcc.center.z);
            }

            // Outlines are split from the same facade; use the bearing plane of its house.
            if (layer >= 6 && tf.name.StartsWith("RevealEdge_", System.StringComparison.Ordinal))
            {
                string code = tf.name.Substring("RevealEdge_".Length);
                string key = code == "D01" ? "06c_Building_D01_ClockTower" : "RevealBld_" + code;
                if (_nameCache.TryGetValue(key, out Transform house))
                {
                    var facade = _items.Find(item => item.transform == house);
                    if (facade != null && facade.hasBasePivot)
                    {
                        basePivotLocal = tf.InverseTransformPoint(house.TransformPoint(facade.basePivotLocal));
                        hasBasePivot = true;
                    }
                }
            }
            // Track the supporting fold through the staggered rise.
            string supportName = tf.name switch
            {
                "06c_Building_D01_ClockTower" or "RevealEdge_D01" or "RevealBld_D02" or "RevealEdge_D02"
                    or "ClockPlaza_ContinuousWetSlate" or "RevealProps_UpperClock" => "RevealTerrace_UpperClock",
                "RevealBld_C02" or "RevealEdge_C02" or "EastMid_ContinuousWetSlate" or "RevealProps_EastMid"
                    => "RevealTerrace_EastMid",
                "RevealBld_A04" or "RevealEdge_A04" or "RevealBld_C03" or "RevealEdge_C03"
                    or "WestHigh_ContinuousWetSlate" => "RevealTerrace_HighFarewell",
                _ => null
            };
            Transform bearing = null;
            if (supportName != null) _nameCache.TryGetValue(supportName, out bearing);
            Vector3 seat = tf.TransformPoint(basePivotLocal);
            _items.Add(new RevealItem
            {
                transform = tf,
                layer = layer,
                delaySec = delay,
                durationSec = Mathf.Max(0.25f, duration),
                kind = kind,
                origLocalPos = tf.localPosition,
                origLocalScale = tf.localScale,
                basePivotLocal = basePivotLocal,
                hasBasePivot = hasBasePivot,
                bearing = bearing,
                bearingPoint = bearing ? bearing.InverseTransformPoint(seat) : Vector3.zero,
                originalBearingInParent = bearing ? tf.parent.InverseTransformPoint(seat) : Vector3.zero,
                renderers = renderers,
                origRendererEnabled = origR,
                colliders = colliders,
                origColliderEnabled = origC,
                particles = particles,
                origParticleRates = origRates,
                isBuildingMesh = isBuilding,
                progress01 = 1f
            });
        }

        public void HideAllImmediate()
        {
            SetRevealLevelImmediate(0);
        }

        public void SetAllRevealedImmediate()
        {
            SetRevealLevelImmediate(MaxLayer);
        }

        public void SetRevealLevelImmediate(int maxLayerInclusive)
        {
            if (!_initialized) return;
            _unlockedLayer = Mathf.Clamp(maxLayerInclusive, 0, MaxLayer);
            EnsureLateRuntimePropsRegistered();

            for (int w = 1; w <= MaxLayer; w++)
            {
                _layerAnimating[w] = false;
                _layerTimers[w] = w <= _unlockedLayer ? 99f : 0f;
            }

            for (int i = 0; i < _items.Count; i++)
            {
                float p = _items[i].layer <= _unlockedLayer ? 1f : 0f;
                ApplyItemProgress(_items[i], p);
            }
            UpdateGatedLights();
            SyncFireflyProgression(immediate: true);
        }

        public void RevealUpToWave(int maxLayerInclusive)
        {
            if (!_initialized) return;
            int target = Mathf.Clamp(maxLayerInclusive, 0, MaxLayer);
            EnsureLateRuntimePropsRegistered();
            if (target <= _unlockedLayer) return;

            for (int w = _unlockedLayer + 1; w <= target; w++)
            {
                _layerTimers[w] = -(w - (_unlockedLayer + 1)) * 0.70f;
                _layerAnimating[w] = true;
            }
            _unlockedLayer = target;

            if (_audioSynth != null && _stageRoot != null)
            {
                _audioSynth.PlayPaperRustle(_stageRoot.TransformPoint(new Vector3(0f, 2.0f, -2.0f)), 0.46f);
            }
            UpdateGatedLights();
            SyncFireflyProgression(immediate: false);
        }

        private void SyncFireflyProgression(bool immediate)
        {
            if (_stageRoot == null) return;
            var swarm = _stageRoot.GetComponentInChildren<FireflySwarmController>(true);
            if (swarm == null) return;

            // Smooth story-driven firefly emergence curve across Layers 0..11:
            // Layer 0 (closed curtain): 0% -> Layer 1 (Prologue A01): 10% -> Layer 5 (Market): 48% -> Layer 11 (Finale): 100% (88 total)
            float ratio = _unlockedLayer switch
            {
                <= 0 => 0.00f,
                1 => 0.10f,
                2 => 0.18f,
                3 => 0.28f,
                4 => 0.38f,
                5 => 0.48f,
                6 => 0.58f,
                7 => 0.68f,
                8 => 0.78f,
                9 => 0.88f,
                10 => 0.94f,
                _ => 1.00f
            };
            swarm.SetStoryRevealProgress(ratio, immediate);
        }

        public int CountVisibleBuildingMeshes()
        {
            int count = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                if (!item.isBuildingMesh || item.renderers == null) continue;
                bool anyEnabled = false;
                for (int r = 0; r < item.renderers.Length; r++)
                {
                    var mr = item.renderers[r] as MeshRenderer;
                    if (mr != null && mr.enabled && mr.gameObject.activeInHierarchy) { anyEnabled = true; break; }
                }
                if (anyEnabled) count++;
            }
            return count;
        }

        private void Update()
        {
            if (!_initialized) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);

            for (int w = 1; w <= MaxLayer; w++)
            {
                if (!_layerAnimating[w]) continue;
                _layerTimers[w] += dt;
                bool anyPending = false;

                for (int i = 0; i < _items.Count; i++)
                {
                    var item = _items[i];
                    if (item.layer != w) continue;
                    float localT = (_layerTimers[w] - item.delaySec) / item.durationSec;
                    float clamped = Mathf.Clamp01(localT);
                    ApplyItemProgress(item, clamped);
                    if (clamped < 1f) anyPending = true;
                }

                if (!anyPending)
                {
                    _layerAnimating[w] = false;
                }
            }
        }

        private void ApplyItemProgress(RevealItem item, float p)
        {
            if (item == null || item.transform == null) return;
            item.progress01 = p;

            bool showRenderers = p > 0.015f;
            bool enableColliders = p >= 0.80f;

            if (item.renderers != null)
            {
                for (int i = 0; i < item.renderers.Length; i++)
                {
                    if (item.renderers[i] != null)
                        item.renderers[i].enabled = showRenderers && item.origRendererEnabled[i];
                }
            }
            if (item.colliders != null)
            {
                for (int i = 0; i < item.colliders.Length; i++)
                {
                    var col = item.colliders[i];
                    if (col == null) continue;
                    // Never toggle heavy static MeshColliders mid-wave (PhysX broadphase re-insert causes a visible frame hitch!)
                    if (col is MeshCollider) continue;
                    bool want = enableColliders && item.origColliderEnabled[i];
                    if (col.enabled != want) col.enabled = want;
                }
            }

            if (item.kind == RevealMotionKind.ParticlesOnly)
            {
                if (item.transform.GetComponent<FireflySwarmController>() != null)
                {
                    // FireflySwarmController manages gradual per-agent story emergence via SetParticles()
                    if (item.particles != null)
                    {
                        for (int i = 0; i < item.particles.Length; i++)
                        {
                            var ps = item.particles[i];
                            if (ps == null) continue;
                            if (p <= 0.015f) ps.Clear();
                            else if (!ps.isPlaying) ps.Play();
                        }
                    }
                    return;
                }
                if (item.particles != null)
                {
                    float ramp = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.08f) / 0.92f));
                    for (int i = 0; i < item.particles.Length; i++)
                    {
                        var ps = item.particles[i];
                        if (ps == null) continue;
                        var em = ps.emission;
                        float baseRate = (item.origParticleRates != null && i < item.origParticleRates.Length) ? item.origParticleRates[i] : 1f;
                        if (p > 0.08f)
                        {
                            em.rateOverTimeMultiplier = baseRate * ramp;
                            if (!ps.isPlaying) ps.Play();
                        }
                        else
                        {
                            em.rateOverTimeMultiplier = 0f;
                            if (ps.isPlaying || ps.particleCount > 0) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        }
                    }
                }
                return;
            }

            if (p >= 0.999f)
            {
                item.transform.localScale = item.origLocalScale;
                if (item.kind == RevealMotionKind.FlyDownSky || item.kind == RevealMotionKind.PopUpGround)
                {
                    item.transform.localPosition = item.origLocalPos;
                }
                return;
            }

            float smooth = p * p * (3f - 2f * p);
            if (item.kind == RevealMotionKind.PopUpGround)
            {
                // Pure monotonic cubic rise strictly anchored to true bottom-center pivot (ZERO overshoot pop / ZERO coplanar flicker!)
                float sy = Mathf.Lerp(0.015f, 1.0f, smooth);
                Vector3 newScale = new Vector3(item.origLocalScale.x, item.origLocalScale.y * sy, item.origLocalScale.z);
                item.transform.localScale = newScale;
                if (item.hasBasePivot)
                {
                    Vector3 deltaScaled = Vector3.Scale(item.origLocalScale - newScale, item.basePivotLocal);
                    Vector3 position = item.origLocalPos + item.transform.localRotation * deltaScaled;
                    if (item.bearing)
                    {
                        Vector3 target = item.bearing.TransformPoint(item.bearingPoint);
                        position += item.transform.parent.InverseTransformPoint(target) - item.originalBearingInParent;
                    }
                    item.transform.localPosition = position;
                }
                else
                {
                    item.transform.localPosition = item.origLocalPos;
                }
            }
            else if (item.kind == RevealMotionKind.FlyDownSky)
            {
                float yOff = (1f - smooth) * 7.5f;
                item.transform.localPosition = item.origLocalPos + new Vector3(0f, yOff, 0f);
                item.transform.localScale = item.origLocalScale;
            }
            else if (item.kind == RevealMotionKind.ScaleInProp)
            {
                float s = Mathf.Lerp(0.01f, 1.0f, smooth);
                item.transform.localScale = item.origLocalScale * s;
            }
        }

        private void UpdateGatedLights()
        {
            for (int i = 0; i < _gatedLights.Count; i++)
            {
                var gl = _gatedLights[i];
                if (gl.light == null) continue;
                gl.light.enabled = gl.origEnabled && gl.layer <= _unlockedLayer;
            }
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != null && t.name == targetName) return t;
            }
            return null;
        }
    }
}
