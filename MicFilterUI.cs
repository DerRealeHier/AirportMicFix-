using UnityEngine;

namespace AirportMicFix
{
    public sealed class MicFilterUI : MonoBehaviour
    {
        private bool _isOpen;
        private Rect _windowRect = new Rect(40, 40, 440, 660);
        private Vector2 _scrollPos;
        private float _smoothedLevel;
        private float _smoothedVad;
        private bool _showAdvancedWebRtc;

        private CursorLockMode _prevLockMode;
        private bool _prevCursorVisible;

        private Texture2D _bgTex;
        private Texture2D _barBgTex;
        private Texture2D _barGreenTex;
        private Texture2D _barYellowTex;
        private Texture2D _barRedTex;
        private Texture2D _barBlueTex;
        private Texture2D _thresholdTex;
        private GUIStyle _headerStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _smallLabelStyle;
        private bool _stylesInit;

        private void Update()
        {
            if (Input.GetKeyDown(ModConfig.ToggleMenuKey.Value))
            {
                ToggleMenu();
            }

            if (_isOpen && Input.GetKeyDown(KeyCode.Escape))
            {
                CloseMenu();
            }

            var mgr = MicFilterManager.Instance;
            float currentLevel = mgr != null ? Mathf.Max(mgr.GetRawPeakLevel(), mgr.GetPostDspPeakLevel()) : 0f;
            float speed = currentLevel > _smoothedLevel ? 25f : 8f;
            _smoothedLevel = Mathf.Lerp(_smoothedLevel, currentLevel, Time.unscaledDeltaTime * speed);

            float currentVad = mgr != null ? mgr.GetAiVadProbability() : 0f;
            _smoothedVad = Mathf.Lerp(_smoothedVad, currentVad, Time.unscaledDeltaTime * 15f);
        }

        private void ToggleMenu()
        {
            if (_isOpen) CloseMenu();
            else OpenMenu();
        }

        private void OpenMenu()
        {
            _isOpen = true;
            _prevLockMode = Cursor.lockState;
            _prevCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseMenu()
        {
            _isOpen = false;
            if (MicFilterManager.Instance != null && MicFilterManager.Instance.LoopbackTestEnabled)
            {
                MicFilterManager.Instance.SetLoopbackTest(false);
            }
            Cursor.lockState = _prevLockMode;
            Cursor.visible = _prevCursorVisible;
        }

        private void OnDestroy()
        {
            DestroyTex(ref _bgTex);
            DestroyTex(ref _barBgTex);
            DestroyTex(ref _barGreenTex);
            DestroyTex(ref _barYellowTex);
            DestroyTex(ref _barRedTex);
            DestroyTex(ref _barBlueTex);
            DestroyTex(ref _thresholdTex);
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex != null)
            {
                Destroy(tex);
                tex = null;
            }
        }

        private void InitStyles()
        {
            if (_stylesInit) return;

            _bgTex = MakeTex(new Color(0.10f, 0.11f, 0.14f, 0.96f));
            _barBgTex = MakeTex(new Color(0.18f, 0.19f, 0.24f, 1f));
            _barGreenTex = MakeTex(new Color(0.22f, 0.82f, 0.45f, 1f));
            _barYellowTex = MakeTex(new Color(0.95f, 0.76f, 0.20f, 1f));
            _barRedTex = MakeTex(new Color(0.92f, 0.28f, 0.28f, 1f));
            _barBlueTex = MakeTex(new Color(0.28f, 0.68f, 1.0f, 1f));
            _thresholdTex = MakeTex(new Color(1.0f, 0.35f, 0.15f, 1f));

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.95f, 0.96f, 0.98f) }
            };

            _sectionStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.45f, 0.82f, 1.0f) }
            };

            _statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                wordWrap = true,
                normal = { textColor = new Color(0.82f, 0.88f, 0.94f) }
            };

            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                normal = { textColor = new Color(0.75f, 0.78f, 0.84f) }
            };

            _stylesInit = true;
        }

        private static Texture2D MakeTex(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private void OnGUI()
        {
            InitStyles();

            if (!_isOpen)
            {
                if (ModConfig.ShowHudIndicator.Value)
                {
                    DrawMiniHud();
                }
                return;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            var prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 0.98f);
            _windowRect = GUI.Window(
                948213,
                _windowRect,
                DrawWindow,
                $"AirportMicFix v{MyPluginInfo.PLUGIN_VERSION} (RNNoise AI)  [{ModConfig.ToggleMenuKey.Value}]");
            GUI.backgroundColor = prevBg;
        }

        private void DrawMiniHud()
        {
            var mgr = MicFilterManager.Instance;
            if (mgr == null || mgr.ActiveRecorder == null) return;

            Rect pill = new Rect(16, Screen.height - 46, 185, 30);
            GUI.DrawTexture(pill, _bgTex);

            bool talking = mgr.IsCurrentlyTransmitting();
            Color badgeColor = talking ? new Color(0.22f, 0.82f, 0.45f) : new Color(0.55f, 0.58f, 0.65f);
            var prevColor = GUI.color;
            GUI.color = badgeColor;
            GUI.Label(new Rect(pill.x + 8, pill.y + 5, 76, 20), talking ? "AI MIC LIVE" : "GATED", _smallLabelStyle);
            GUI.color = prevColor;

            Rect barRect = new Rect(pill.x + 86, pill.y + 9, 88, 12);
            DrawLevelBar(barRect, _smoothedLevel, ModConfig.NoiseGateEnabled.Value ? ModConfig.GateThreshold.Value : -1f, 0.35f, false);
        }

        private void DrawWindow(int id)
        {
            var mgr = MicFilterManager.Instance;
            GUILayout.Space(4);

            // Status & Master Toggle
            GUILayout.BeginHorizontal();
            bool enabled = GUILayout.Toggle(ModConfig.Enabled.Value, " Mod Enabled (Master Switch)");
            if (enabled != ModConfig.Enabled.Value) ModConfig.Enabled.Value = enabled;
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(60)))
            {
                CloseMenu();
            }
            GUILayout.EndHorizontal();

            GUILayout.Label(mgr != null ? $"Status: {mgr.StatusMessage}" : "Status: Initializing...", _statusStyle);
            GUILayout.Space(6);

            // Live Mic + AI Speech Confidence Meters
            DrawMeterSection(mgr);
            GUILayout.Space(8);

            // Scrollable Controls
            _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.ExpandHeight(true));

            // 1-Click Presets
            GUILayout.Label("Quick Presets", _sectionStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Airport / Jet")) ModConfig.ApplyAirportPreset();
            if (GUILayout.Button("Balanced")) ModConfig.ApplyBalancedPreset();
            if (GUILayout.Button("Light")) ModConfig.ApplyLightPreset();
            if (GUILayout.Button("Bypass")) ModConfig.ApplyBypassPreset();
            GUILayout.EndHorizontal();
            GUILayout.Space(10);

            // AI Noise Suppression (RNNoise) Section
            GUILayout.Label("AI Noise Suppression (RNNoise Neural Network)", _sectionStyle);

            bool aiOn = GUILayout.Toggle(ModConfig.AiNoiseSuppression.Value, " Enable AI Noise Suppression (kills airport WHILE talking!)");
            if (aiOn != ModConfig.AiNoiseSuppression.Value) ModConfig.AiNoiseSuppression.Value = aiOn;

            if (ModConfig.AiNoiseSuppression.Value)
            {
                GUILayout.Label($"AI Suppression Strength: {Mathf.RoundToInt(ModConfig.AiStrength.Value * 100)}%", _smallLabelStyle);
                float aiStrength = GUILayout.HorizontalSlider(ModConfig.AiStrength.Value, 0.0f, 1.0f);
                if (Mathf.Abs(aiStrength - ModConfig.AiStrength.Value) > 0.01f)
                {
                    ModConfig.AiStrength.Value = aiStrength;
                }

                bool aiVad = GUILayout.Toggle(ModConfig.AiSpeechGateEnabled.Value, " AI Speech Gate (smoothly mutes non-speech noise)");
                if (aiVad != ModConfig.AiSpeechGateEnabled.Value) ModConfig.AiSpeechGateEnabled.Value = aiVad;

                if (ModConfig.AiSpeechGateEnabled.Value)
                {
                    GUILayout.Label($"AI Speech Confidence Threshold: {Mathf.RoundToInt(ModConfig.AiSpeechGateThreshold.Value * 100)}% (orange line on AI bar)", _smallLabelStyle);
                    float vadThresh = GUILayout.HorizontalSlider(ModConfig.AiSpeechGateThreshold.Value, 0.05f, 0.90f);
                    if (Mathf.Abs(vadThresh - ModConfig.AiSpeechGateThreshold.Value) > 0.01f)
                    {
                        ModConfig.AiSpeechGateThreshold.Value = vadThresh;
                    }
                }
            }

            bool hp = GUILayout.Toggle(ModConfig.HighPassFilter.Value, " 85 Hz High-Pass Filter (cuts low rumble / wind / breathing)");
            if (hp != ModConfig.HighPassFilter.Value) ModConfig.HighPassFilter.Value = hp;

            GUILayout.Space(10);

            // Noise Gate Section
            GUILayout.Label("Noise Gate (Blocks Idle Noise)", _sectionStyle);
            bool gate = GUILayout.Toggle(ModConfig.NoiseGateEnabled.Value, " Enable Photon Noise Gate");
            if (gate != ModConfig.NoiseGateEnabled.Value) ModConfig.NoiseGateEnabled.Value = gate;

            GUILayout.Label($"Gate Threshold: {ModConfig.GateThreshold.Value:F3}  (orange line on mic meter)", _smallLabelStyle);
            float threshold = GUILayout.HorizontalSlider(ModConfig.GateThreshold.Value, 0.0f, 0.25f);
            if (Mathf.Abs(threshold - ModConfig.GateThreshold.Value) > 0.0005f)
            {
                ModConfig.GateThreshold.Value = threshold;
            }

            GUILayout.Label($"Gate Hold Time: {ModConfig.GateHoldTimeMs.Value} ms  (prevents cutting off words)", _smallLabelStyle);
            int holdMs = Mathf.RoundToInt(GUILayout.HorizontalSlider(ModConfig.GateHoldTimeMs.Value, 50f, 1200f));
            if (holdMs != ModConfig.GateHoldTimeMs.Value)
            {
                ModConfig.GateHoldTimeMs.Value = holdMs;
            }

            GUILayout.Space(4);
            GUI.enabled = mgr != null && mgr.ActiveRecorder != null && !mgr.IsCalibrating;
            if (GUILayout.Button(mgr != null && mgr.IsCalibrating ? "Calibrating... Stay Quiet (2s)" : "Auto-Calibrate Noise Floor (Stay Quiet 2s)"))
            {
                mgr?.TriggerAutoCalibrate(2000);
            }
            GUI.enabled = true;

            GUILayout.Space(10);

            // Gain & Soft Limiter Section
            GUILayout.Label("Volume & Anti-Earrape Limiter", _sectionStyle);
            GUILayout.Label($"Mic Gain: {ModConfig.MicGain.Value:F2}x", _smallLabelStyle);
            float gain = GUILayout.HorizontalSlider(ModConfig.MicGain.Value, 0.1f, 2.5f);
            if (Mathf.Abs(gain - ModConfig.MicGain.Value) > 0.01f)
            {
                ModConfig.MicGain.Value = gain;
            }

            bool limiter = GUILayout.Toggle(ModConfig.SoftLimiterEnabled.Value, " Anti-Earrape Soft Limiter (smooths screaming peaks)");
            if (limiter != ModConfig.SoftLimiterEnabled.Value) ModConfig.SoftLimiterEnabled.Value = limiter;

            if (ModConfig.SoftLimiterEnabled.Value)
            {
                GUILayout.Label($"Limiter Max Ceiling: {Mathf.RoundToInt(ModConfig.LimiterCeiling.Value * 100)}%", _smallLabelStyle);
                float ceiling = GUILayout.HorizontalSlider(ModConfig.LimiterCeiling.Value, 0.25f, 1.0f);
                if (Mathf.Abs(ceiling - ModConfig.LimiterCeiling.Value) > 0.01f)
                {
                    ModConfig.LimiterCeiling.Value = ceiling;
                }
            }

            GUILayout.Space(10);

            // Collapsible Legacy WebRTC DSP (optional, off by default so RNNoise stays clean)
            if (GUILayout.Button(_showAdvancedWebRtc ? "▼ Advanced / Legacy WebRTC DSP (Optional)" : "► Advanced / Legacy WebRTC DSP (Optional)"))
            {
                _showAdvancedWebRtc = !_showAdvancedWebRtc;
            }

            if (_showAdvancedWebRtc)
            {
                bool aec = GUILayout.Toggle(ModConfig.EchoCancellation.Value, " Echo Cancellation (AEC - only for speakers)");
                if (aec != ModConfig.EchoCancellation.Value) ModConfig.EchoCancellation.Value = aec;

                bool agc = GUILayout.Toggle(ModConfig.AutoGainControl.Value, " Auto Gain Control (AGC - warning: can boost noise)");
                if (agc != ModConfig.AutoGainControl.Value) ModConfig.AutoGainControl.Value = agc;

                bool wns = GUILayout.Toggle(ModConfig.WebRtcNoiseSuppression.Value, " Stack Legacy WebRTC Noise Suppression");
                if (wns != ModConfig.WebRtcNoiseSuppression.Value) ModConfig.WebRtcNoiseSuppression.Value = wns;
            }

            GUILayout.Space(10);

            // Testing & HUD
            GUILayout.Label("Testing & HUD", _sectionStyle);
            GUI.enabled = mgr != null && mgr.ActiveRecorder != null;
            bool loopback = GUILayout.Toggle(
                mgr != null && mgr.LoopbackTestEnabled,
                " Test My Mic (Hear Yourself Live - auto-off on close)");
            if (mgr != null && loopback != mgr.LoopbackTestEnabled)
            {
                mgr.SetLoopbackTest(loopback);
            }
            GUI.enabled = true;

            bool hud = GUILayout.Toggle(ModConfig.ShowHudIndicator.Value, " Show mini Mic/Gate HUD in bottom-left");
            if (hud != ModConfig.ShowHudIndicator.Value) ModConfig.ShowHudIndicator.Value = hud;

            GUILayout.EndScrollView();

            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawMeterSection(MicFilterManager mgr)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Live Mic Level", _headerStyle);
            GUILayout.FlexibleSpace();

            string stateText;
            Color stateColor;
            if (mgr == null || mgr.ActiveRecorder == null)
            {
                stateText = "NO LOBBY";
                stateColor = new Color(0.65f, 0.65f, 0.70f);
            }
            else if (mgr.IsCalibrating)
            {
                stateText = "CALIBRATING...";
                stateColor = new Color(0.95f, 0.78f, 0.20f);
            }
            else if (mgr.IsCurrentlyTransmitting())
            {
                stateText = "TRANSMITTING";
                stateColor = new Color(0.25f, 0.88f, 0.45f);
            }
            else
            {
                stateText = "GATED (MUTED)";
                stateColor = new Color(0.60f, 0.65f, 0.72f);
            }

            var prevColor = GUI.color;
            GUI.color = stateColor;
            GUILayout.Label(stateText, _headerStyle);
            GUI.color = prevColor;
            GUILayout.EndHorizontal();

            Rect barRect = GUILayoutUtility.GetRect(10, 18, GUILayout.ExpandWidth(true));
            float marker = (ModConfig.Enabled.Value && ModConfig.NoiseGateEnabled.Value)
                ? ModConfig.GateThreshold.Value
                : -1f;
            DrawLevelBar(barRect, _smoothedLevel, marker, 0.35f, false);

            // AI Speech Confidence Bar
            if (ModConfig.Enabled.Value && ModConfig.AiNoiseSuppression.Value)
            {
                GUILayout.Space(4);
                GUILayout.BeginHorizontal();
                GUILayout.Label("AI Speech Detection (RNNoise)", _smallLabelStyle);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{Mathf.RoundToInt(_smoothedVad * 100)}%", _smallLabelStyle);
                GUILayout.EndHorizontal();

                Rect vadRect = GUILayoutUtility.GetRect(10, 12, GUILayout.ExpandWidth(true));
                float vadMarker = ModConfig.AiSpeechGateEnabled.Value ? ModConfig.AiSpeechGateThreshold.Value : -1f;
                DrawLevelBar(vadRect, _smoothedVad, vadMarker, 1.0f, true);
            }
        }

        private void DrawLevelBar(Rect rect, float value, float thresholdMarker, float maxScale, bool blueBar)
        {
            GUI.DrawTexture(rect, _barBgTex);

            float visualFill = Mathf.Clamp01(value / maxScale);
            if (visualFill > 0.001f)
            {
                Texture2D fillTex = blueBar
                    ? _barBlueTex
                    : (visualFill > 0.85f ? _barRedTex : (visualFill > 0.55f ? _barYellowTex : _barGreenTex));
                GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * visualFill, rect.height), fillTex);
            }

            if (thresholdMarker >= 0f)
            {
                float markerPos = Mathf.Clamp01(thresholdMarker / maxScale);
                float x = rect.x + rect.width * markerPos;
                GUI.DrawTexture(new Rect(x - 1f, rect.y - 2f, 3f, rect.height + 4f), _thresholdTex);
            }
        }
    }
}
