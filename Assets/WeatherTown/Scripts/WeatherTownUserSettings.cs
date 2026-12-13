using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WeatherTown
{
    public enum CameraViewMode
    {
        FreeRoam = 0,
        TrackOrbit = 1,
        ObserverThirdPerson = 2,
        ObserverFirstPerson = 3
    }

    public enum CameraTrackStyle
    {
        StoryActTrack = 0,
        FullTownLoop = 1
    }

    public enum GameAction
    {
        MoveForward = 0,
        MoveBackward = 1,
        MoveLeft = 2,
        MoveRight = 3,
        MoveUp = 4,
        MoveDown = 5,
        MoveFast = 6,
        ToggleCameraMode = 7,
        TrackPlayPause = 8,
        OpenSettings = 9,
        ToggleScale = 10,
        WindowPeek = 11,
        AdvanceStory = 12,
        ToggleShutter = 13,
        ToggleDof = 14,
        ToggleReflection = 15,
        TogglePostProcess = 16,
        ToggleHud = 17,
        CameraDollyIn = 18,
        CameraDollyOut = 19,
        ToggleObserverPerspective = 20,
        ToggleObserverShrink = 21,
        ToggleTopLeftHudVisibility = 22
    }

    public static class WeatherTownUserSettings
    {
        private const string PrefPrefix = "WT_V27_";

        private static bool _loaded;
        private static bool _muted;
        private static float _masterVolume = 1.0f;
        private static float _musicVolume = 1.0f;
        private static float _voiceVolume = 1.0f;
        private static float _ambienceVolume = 0.90f;
        private static float _sfxVolume = 0.95f;

        private static CameraViewMode _viewMode = CameraViewMode.ObserverFirstPerson;
        private static CameraTrackStyle _trackStyle = CameraTrackStyle.FullTownLoop;
        private static bool _trackPlaying = true;
        private static float _trackSpeed = 1.0f;
        private static float _freeMoveSpeed = 2.6f;
        private static float _lookSensitivity = 0.14f;
        private static bool _enableCameraCollision = true;
        private static bool _hideTopLeftHud = false;

        private const float DefaultSurroundBrightness = 0.06f;
        private const float DefaultStageKeyIntensity = 1.34f;
        private const float DefaultShadowContrast = 0.80f;
        private const float DefaultKeyAzimuthDeg = -52f;
        private const float DefaultKeyElevationDeg = 33f;
        private const float DefaultStageColorTemp = 0.22f;
        private const float DefaultSpotBeamIntensity = 1.00f;
        private const float DefaultPracticalGlowMul = 1.20f;

        private static float _surroundBrightness = DefaultSurroundBrightness;
        private static float _stageKeyIntensity = DefaultStageKeyIntensity;
        private static float _shadowContrast = DefaultShadowContrast;
        private static float _keyAzimuthDeg = DefaultKeyAzimuthDeg;
        private static float _keyElevationDeg = DefaultKeyElevationDeg;
        private static float _stageColorTemp = DefaultStageColorTemp;
        private static float _spotBeamIntensity = DefaultSpotBeamIntensity;
        private static float _practicalGlowMul = DefaultPracticalGlowMul;
        public static int LightingRevision { get; private set; } = 1;

        private static readonly GameAction[] AllActionsOrder = (GameAction[])Enum.GetValues(typeof(GameAction));
        private static readonly Dictionary<GameAction, Key> KeyMap = new Dictionary<GameAction, Key>();

        public static bool IsSettingsOpen;
        public static bool IsRebinding;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnBeforeSceneLoad()
        {
            _loaded = false;
            EnsureLoaded();
            ApplyMasterAudio();
        }

        public static GameAction[] AllActions => AllActionsOrder;

        public static bool Muted
        {
            get { EnsureLoaded(); return _muted; }
            set { EnsureLoaded(); _muted = value; ApplyMasterAudio(); Save(); }
        }

        public static float MasterVolume
        {
            get { EnsureLoaded(); return _masterVolume; }
            set { EnsureLoaded(); _masterVolume = Mathf.Clamp01(value); ApplyMasterAudio(); }
        }

        public static float MusicVolume
        {
            get { EnsureLoaded(); return _musicVolume; }
            set { EnsureLoaded(); _musicVolume = Mathf.Clamp(value, 0f, 1.5f); }
        }

        public static float VoiceVolume
        {
            get { EnsureLoaded(); return _voiceVolume; }
            set { EnsureLoaded(); _voiceVolume = Mathf.Clamp(value, 0f, 1.5f); }
        }

        public static float AmbienceVolume
        {
            get { EnsureLoaded(); return _ambienceVolume; }
            set { EnsureLoaded(); _ambienceVolume = Mathf.Clamp01(value); }
        }

        public static float SfxVolume
        {
            get { EnsureLoaded(); return _sfxVolume; }
            set { EnsureLoaded(); _sfxVolume = Mathf.Clamp01(value); }
        }

        public static float EffectiveMusicScale
        {
            get { EnsureLoaded(); return _muted ? 0f : _masterVolume * _musicVolume; }
        }

        public static float EffectiveVoiceScale
        {
            get { EnsureLoaded(); return _muted ? 0f : _masterVolume * _voiceVolume; }
        }

        public static float EffectiveAmbienceScale
        {
            get { EnsureLoaded(); return _muted ? 0f : _masterVolume * _ambienceVolume; }
        }

        public static float EffectiveSfxScale
        {
            get { EnsureLoaded(); return _muted ? 0f : _masterVolume * _sfxVolume; }
        }

        public static CameraViewMode ViewMode
        {
            get { EnsureLoaded(); return _viewMode; }
            set { EnsureLoaded(); _viewMode = value; Save(); }
        }

        public static CameraTrackStyle TrackStyle
        {
            get { EnsureLoaded(); return _trackStyle; }
            set { EnsureLoaded(); _trackStyle = value; Save(); }
        }

        public static bool TrackPlaying
        {
            get { EnsureLoaded(); return _trackPlaying; }
            set { EnsureLoaded(); _trackPlaying = value; Save(); }
        }

        public static float TrackSpeed
        {
            get { EnsureLoaded(); return _trackSpeed; }
            set { EnsureLoaded(); _trackSpeed = Mathf.Clamp(value, 0.2f, 2.5f); }
        }

        public static float FreeMoveSpeed
        {
            get { EnsureLoaded(); return _freeMoveSpeed; }
            set { EnsureLoaded(); _freeMoveSpeed = Mathf.Clamp(value, 1.0f, 6.0f); }
        }

        public static float LookSensitivity
        {
            get { EnsureLoaded(); return _lookSensitivity; }
            set { EnsureLoaded(); _lookSensitivity = Mathf.Clamp(value, 0.05f, 0.35f); }
        }

        public static bool EnableCameraCollision
        {
            get { EnsureLoaded(); return _enableCameraCollision; }
            set { EnsureLoaded(); _enableCameraCollision = value; Save(); }
        }

        public static bool HideTopLeftHud
        {
            get { EnsureLoaded(); return _hideTopLeftHud; }
            set { EnsureLoaded(); _hideTopLeftHud = value; Save(); }
        }

        public static float SurroundBrightness
        {
            get { EnsureLoaded(); return _surroundBrightness; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, 0.02f, 1.00f);
                if (!Mathf.Approximately(v, _surroundBrightness)) { _surroundBrightness = v; LightingRevision++; }
            }
        }

        public static float StageKeyIntensity
        {
            get { EnsureLoaded(); return _stageKeyIntensity; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, 0.40f, 2.20f);
                if (!Mathf.Approximately(v, _stageKeyIntensity)) { _stageKeyIntensity = v; LightingRevision++; }
            }
        }

        public static float ShadowContrast
        {
            get { EnsureLoaded(); return _shadowContrast; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp01(value);
                if (!Mathf.Approximately(v, _shadowContrast)) { _shadowContrast = v; LightingRevision++; }
            }
        }

        public static float KeyAzimuthDeg
        {
            get { EnsureLoaded(); return _keyAzimuthDeg; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, -180f, 180f);
                if (!Mathf.Approximately(v, _keyAzimuthDeg)) { _keyAzimuthDeg = v; LightingRevision++; }
            }
        }

        public static float KeyElevationDeg
        {
            get { EnsureLoaded(); return _keyElevationDeg; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, 12f, 78f);
                if (!Mathf.Approximately(v, _keyElevationDeg)) { _keyElevationDeg = v; LightingRevision++; }
            }
        }

        public static float StageColorTemp
        {
            get { EnsureLoaded(); return _stageColorTemp; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, -1f, 1f);
                if (!Mathf.Approximately(v, _stageColorTemp)) { _stageColorTemp = v; LightingRevision++; }
            }
        }

        public static float SpotBeamIntensity
        {
            get { EnsureLoaded(); return _spotBeamIntensity; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, 0f, 2.0f);
                if (!Mathf.Approximately(v, _spotBeamIntensity)) { _spotBeamIntensity = v; LightingRevision++; }
            }
        }

        public static float PracticalGlowMul
        {
            get { EnsureLoaded(); return _practicalGlowMul; }
            set
            {
                EnsureLoaded();
                float v = Mathf.Clamp(value, 0.30f, 2.00f);
                if (!Mathf.Approximately(v, _practicalGlowMul)) { _practicalGlowMul = v; LightingRevision++; }
            }
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            _muted = PlayerPrefs.GetInt(PrefPrefix + "Muted", 0) != 0;
            _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "VolMaster", 0.85f));
            _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "VolMusic", 0.85f));
            _ambienceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "VolAmbience", 0.85f));
            _sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefPrefix + "VolSfx", 0.90f));

            if (PlayerPrefs.GetInt(PrefPrefix + "V42VrFirstPersonDefaultMigrated", 0) == 0)
            {
                _viewMode = CameraViewMode.ObserverFirstPerson;
                PlayerPrefs.SetInt(PrefPrefix + "ViewMode", (int)_viewMode);
                PlayerPrefs.SetInt(PrefPrefix + "V42VrFirstPersonDefaultMigrated", 1);
                PlayerPrefs.Save();
            }
            else
            {
                _viewMode = (CameraViewMode)Mathf.Clamp(
                    PlayerPrefs.GetInt(PrefPrefix + "ViewMode", (int)CameraViewMode.ObserverFirstPerson), 0, 3);
            }
            _trackStyle = (CameraTrackStyle)Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "TrackStyle", 1), 0, 1);
            _trackPlaying = PlayerPrefs.GetInt(PrefPrefix + "TrackPlaying", 1) != 0;
            _trackSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "TrackSpeed", 1.0f), 0.2f, 2.5f);
            _freeMoveSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "FreeSpeed", 2.6f), 1.0f, 6.0f);
            _lookSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "LookSens", 0.14f), 0.05f, 0.35f);
            _enableCameraCollision = PlayerPrefs.GetInt(PrefPrefix + "CamCollision", 1) != 0;
            _hideTopLeftHud = PlayerPrefs.GetInt(PrefPrefix + "HideTopLeftHud", 0) != 0;

            // Lock visual/camera defaults cleanly while persisting player's VR Music & Voice volume preferences!
            _muted = false;
            _masterVolume = 1.0f;
            _musicVolume = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "VolMusicV2", 1.0f), 0f, 1.5f);
            _voiceVolume = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "VolVoiceV2", 1.0f), 0f, 1.5f);
            _ambienceVolume = 0.90f;
            _sfxVolume = 0.95f;
            _viewMode = CameraViewMode.ObserverFirstPerson;
            _trackStyle = CameraTrackStyle.FullTownLoop;
            _trackPlaying = true;
            _trackSpeed = 1.0f;
            _freeMoveSpeed = 2.6f;
            _lookSensitivity = 0.14f;
            _enableCameraCollision = true;
            _hideTopLeftHud = false;

            _surroundBrightness = DefaultSurroundBrightness;
            _stageKeyIntensity = DefaultStageKeyIntensity;
            _shadowContrast = DefaultShadowContrast;
            _keyAzimuthDeg = DefaultKeyAzimuthDeg;
            _keyElevationDeg = DefaultKeyElevationDeg;
            _stageColorTemp = DefaultStageColorTemp;
            _spotBeamIntensity = DefaultSpotBeamIntensity;
            _practicalGlowMul = DefaultPracticalGlowMul;
            LightingRevision++;

            KeyMap.Clear();
            foreach (var action in AllActionsOrder)
            {
                KeyMap[action] = GetDefaultKey(action);
            }
        }

        public static void SaveAudioVolumes()
        {
            EnsureLoaded();
            PlayerPrefs.SetFloat(PrefPrefix + "VolMusicV2", _musicVolume);
            PlayerPrefs.SetFloat(PrefPrefix + "VolVoiceV2", _voiceVolume);
            PlayerPrefs.Save();
        }

        public static void Save()
        {
            SaveAudioVolumes();
        }

        public static void ApplyMasterAudio()
        {
            EnsureLoaded();
            AudioListener.volume = _muted ? 0f : _masterVolume;
        }

        public static Key GetDefaultKey(GameAction action)
        {
            switch (action)
            {
                case GameAction.MoveForward: return Key.W;
                case GameAction.MoveBackward: return Key.S;
                case GameAction.MoveLeft: return Key.A;
                case GameAction.MoveRight: return Key.D;
                case GameAction.MoveUp: return Key.PageUp; // E reserved exclusively for Story/World Interact!
                case GameAction.MoveDown: return Key.Q;
                case GameAction.MoveFast: return Key.LeftShift;
                case GameAction.ToggleCameraMode: return Key.V; // F reserved exclusively for Two-Hand Clap!
                case GameAction.TrackPlayPause: return Key.None;
                case GameAction.OpenSettings: return Key.None; // Settings Center removed
                case GameAction.ToggleScale: return Key.Tab;
                case GameAction.WindowPeek: return Key.C;
                case GameAction.AdvanceStory: return Key.Space;
                case GameAction.ToggleShutter: return Key.B;
                case GameAction.ToggleDof: return Key.None;
                case GameAction.ToggleReflection: return Key.None;
                case GameAction.TogglePostProcess: return Key.None;
                case GameAction.ToggleHud: return Key.None; // H reserved exclusively for Open-Palm Bird Summon!
                case GameAction.CameraDollyIn: return Key.R;
                case GameAction.CameraDollyOut: return Key.X;
                case GameAction.ToggleObserverPerspective: return Key.P;
                case GameAction.ToggleObserverShrink: return Key.Z;
                case GameAction.ToggleTopLeftHudVisibility: return Key.F9;
                default: return Key.None;
            }
        }

        public static string GetActionLabel(GameAction action)
        {
            switch (action)
            {
                case GameAction.MoveForward: return "前进 / 沿视线推进";
                case GameAction.MoveBackward: return "后退 / 沿视线拉远";
                case GameAction.MoveLeft: return "左移 / 轨道后退";
                case GameAction.MoveRight: return "右移 / 轨道前进";
                case GameAction.MoveUp: return "镜头上升";
                case GameAction.MoveDown: return "镜头下降";
                case GameAction.MoveFast: return "加速移动";
                case GameAction.ToggleCameraMode: return "轮换视角（3P / 1P / 自由 / 轨道）";
                case GameAction.TrackPlayPause: return "轨道播放 / 暂停";
                case GameAction.OpenSettings: return "打开 / 关闭设置面板";
                case GameAction.ToggleScale: return "切换微缩台 / 观众席";
                case GameAction.WindowPeek: return "俯身探看窗内";
                case GameAction.AdvanceStory: return "推进 / 接伞下一幕";
                case GameAction.ToggleShutter: return "开关 A01 窗百叶";
                case GameAction.ToggleDof: return "开关移轴景深";
                case GameAction.ToggleReflection: return "开关地面镜面倒影";
                case GameAction.TogglePostProcess: return "开关电影后处理";
                case GameAction.ToggleHud: return "显示 / 隐藏操作提示";
                case GameAction.CameraDollyIn: return "自由镜头推进（拉近）";
                case GameAction.CameraDollyOut: return "自由镜头拉远（退后）";
                case GameAction.ToggleObserverPerspective: return "切换观测者 第一 / 第三人称";
                case GameAction.ToggleObserverShrink: return "观测者 缩身入镇 / 返回剧场";
                case GameAction.ToggleTopLeftHudVisibility: return "完全隐藏 / 显示左上角快捷栏";
                default: return action.ToString();
            }
        }

        public static Key GetKey(GameAction action)
        {
            EnsureLoaded();
            return KeyMap.TryGetValue(action, out var k) ? k : GetDefaultKey(action);
        }

        public static string GetKeyDisplayName(GameAction action)
        {
            return FormatKeyName(GetKey(action));
        }

        public static string FormatKeyName(Key k)
        {
            switch (k)
            {
                case Key.LeftShift: return "L-Shift";
                case Key.RightShift: return "R-Shift";
                case Key.LeftCtrl: return "L-Ctrl";
                case Key.RightCtrl: return "R-Ctrl";
                case Key.LeftAlt: return "L-Alt";
                case Key.RightAlt: return "R-Alt";
                case Key.Escape: return "Esc";
                case Key.Space: return "Space";
                case Key.Tab: return "Tab";
                case Key.Enter: return "Enter";
                case Key.NumpadEnter: return "NumEnter";
                case Key.Backspace: return "Backspace";
                case Key.PageUp: return "PgUp";
                case Key.PageDown: return "PgDn";
                case Key.Equals: return "=";
                case Key.Minus: return "-";
                case Key.NumpadPlus: return "Num+";
                case Key.NumpadMinus: return "Num-";
                case Key.UpArrow: return "↑";
                case Key.DownArrow: return "↓";
                case Key.LeftArrow: return "←";
                case Key.RightArrow: return "→";
                case Key.Digit0: return "0";
                case Key.Digit1: return "1";
                case Key.Digit2: return "2";
                case Key.Digit3: return "3";
                case Key.Digit4: return "4";
                case Key.Digit5: return "5";
                case Key.Digit6: return "6";
                case Key.Digit7: return "7";
                case Key.Digit8: return "8";
                case Key.Digit9: return "9";
                default: return k.ToString();
            }
        }

        public static bool IsBindableKey(Key k)
        {
            if (k == Key.None) return false;
            int code = (int)k;
            // Filter OS/system/IME keys and lock keys so rebinding remains reliable across keyboards
            if (k == Key.LeftMeta || k == Key.RightMeta || k == Key.ContextMenu ||
                k == Key.CapsLock || k == Key.NumLock || k == Key.ScrollLock ||
                k == Key.PrintScreen || k == Key.Pause || k == Key.IMESelected)
            {
                return false;
            }
            return code > 0 && Enum.IsDefined(typeof(Key), k);
        }

        public static void SetKey(GameAction action, Key newKey, out GameAction? swappedAction)
        {
            EnsureLoaded();
            swappedAction = null;
            if (!IsBindableKey(newKey)) return;

            Key prevKey = GetKey(action);
            if (prevKey == newKey) return;

            foreach (var other in AllActionsOrder)
            {
                if (other == action) continue;
                if (GetKey(other) == newKey)
                {
                    KeyMap[other] = prevKey;
                    swappedAction = other;
                    break;
                }
            }
            KeyMap[action] = newKey;
            Save();
        }

        public static bool IsPressed(GameAction action)
        {
            EnsureLoaded();
            if (IsRebinding) return false;
            if (IsSettingsOpen && action != GameAction.OpenSettings) return false;
            var kb = Keyboard.current;
            if (kb == null) return false;
            Key k = GetKey(action);
            if (k == Key.None) return false;
            var ctrl = kb[k];
            return ctrl != null && ctrl.isPressed;
        }

        public static bool WasPressedThisFrame(GameAction action)
        {
            EnsureLoaded();
            if (IsRebinding) return false;
            if (IsSettingsOpen && action != GameAction.OpenSettings) return false;
            var kb = Keyboard.current;
            if (kb == null) return false;
            Key k = GetKey(action);
            if (k == Key.None) return false;
            var ctrl = kb[k];
            return ctrl != null && ctrl.wasPressedThisFrame;
        }

        public static void ResetAudio()
        {
            EnsureLoaded();
            _muted = false;
            _masterVolume = 0.85f;
            _musicVolume = 0.85f;
            _ambienceVolume = 0.85f;
            _sfxVolume = 0.90f;
            ApplyMasterAudio();
            Save();
        }

        public static void ResetCamera()
        {
            EnsureLoaded();
            _viewMode = CameraViewMode.ObserverFirstPerson;
            _trackStyle = CameraTrackStyle.FullTownLoop;
            _trackPlaying = true;
            _trackSpeed = 1.0f;
            _freeMoveSpeed = 2.6f;
            _lookSensitivity = 0.14f;
            _enableCameraCollision = true;
            _hideTopLeftHud = false;
            Save();
        }

        public static void ResetKeybindings()
        {
            EnsureLoaded();
            foreach (var action in AllActionsOrder)
            {
                KeyMap[action] = GetDefaultKey(action);
            }
            Save();
        }

        public static void ResetLighting(bool saveNow = true)
        {
            EnsureLoaded();
            _surroundBrightness = DefaultSurroundBrightness;
            _stageKeyIntensity = DefaultStageKeyIntensity;
            _shadowContrast = DefaultShadowContrast;
            _keyAzimuthDeg = DefaultKeyAzimuthDeg;
            _keyElevationDeg = DefaultKeyElevationDeg;
            _stageColorTemp = DefaultStageColorTemp;
            _spotBeamIntensity = DefaultSpotBeamIntensity;
            _practicalGlowMul = DefaultPracticalGlowMul;
            LightingRevision++;
            if (saveNow) Save();
        }

        public static void ResetAll()
        {
            ResetAudio();
            ResetCamera();
            ResetKeybindings();
            ResetLighting();
        }
    }
}
