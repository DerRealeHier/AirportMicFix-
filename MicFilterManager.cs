using System;
using System.Collections.Generic;
using HarmonyLib;
using Photon.Voice.Unity;
using POpusCodec.Enums;
using UnityEngine;

namespace AirportMicFix
{
    public sealed class MicFilterManager : MonoBehaviour
    {
        public static MicFilterManager Instance { get; private set; }

        public Recorder ActiveRecorder { get; private set; }
        public WebRtcAudioDsp ActiveDsp { get; private set; }
        public AirportMicProcessorComponent ActiveProcessor { get; private set; }

        public bool IsCalibrating { get; private set; }
        public string StatusMessage { get; private set; } = "Waiting for voice lobby...";
        public bool LoopbackTestEnabled { get; private set; }

        private readonly HashSet<int> _initializedRecorders = new HashSet<int>();
        private float _nextScanTime;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            ModConfig.OnSettingsChanged += ApplySettingsToActiveRecorder;
            RnNoiseNative.EnsureLoaded();
        }

        private void OnDestroy()
        {
            ModConfig.OnSettingsChanged -= ApplySettingsToActiveRecorder;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (Time.unscaledTime >= _nextScanTime)
            {
                _nextScanTime = Time.unscaledTime + 0.5f;
                EnsureActiveRecorder();
            }

            // Re-enforce Noise Gate settings in case the game resets them on scene/voice change.
            if (ActiveRecorder != null && !IsCalibrating)
            {
                bool gateOn = ModConfig.Enabled.Value && ModConfig.NoiseGateEnabled.Value;
                if (ActiveRecorder.VoiceDetection != gateOn)
                {
                    ActiveRecorder.VoiceDetection = gateOn;
                }

                if (gateOn)
                {
                    float targetThreshold = ModConfig.GateThreshold.Value;
                    if (Mathf.Abs(ActiveRecorder.VoiceDetectionThreshold - targetThreshold) > 0.0005f)
                    {
                        ActiveRecorder.VoiceDetectionThreshold = targetThreshold;
                    }

                    int targetHold = ModConfig.GateHoldTimeMs.Value;
                    if (ActiveRecorder.VoiceDetectionDelayMs != targetHold)
                    {
                        ActiveRecorder.VoiceDetectionDelayMs = targetHold;
                    }
                }
            }
        }

        public void RegisterRecorder(Recorder recorder)
        {
            if (recorder == null) return;

            bool isNewRecorder = ActiveRecorder != recorder || !_initializedRecorders.Contains(recorder.GetInstanceID());
            ActiveRecorder = recorder;

            if (!isNewRecorder)
            {
                ApplySettingsToActiveRecorder();
                return;
            }

            _initializedRecorders.Add(recorder.GetInstanceID());

            // Upgrade Recorder to 48 kHz so RNNoise AI runs at its native 48 kHz with zero resampling latency!
            bool changedSampleRate = false;
            if (recorder.SamplingRate != SamplingRate.Sampling48000)
            {
                recorder.SamplingRate = SamplingRate.Sampling48000;
                changedSampleRate = true;
                Plugin.Log.LogInfo("Set Photon Voice Recorder SamplingRate to 48000 Hz for native RNNoise AI.");
            }

            // Attach custom RNNoise AI + High-Pass + Limiter component
            bool procNewlyAdded = false;
            var proc = recorder.gameObject.GetComponent<AirportMicProcessorComponent>();
            if (proc == null)
            {
                proc = recorder.gameObject.AddComponent<AirportMicProcessorComponent>();
                procNewlyAdded = true;
            }
            ActiveProcessor = proc;

            // Attach Photon's optional WebRTC Audio DSP component (for optional AEC / legacy DSP)
            bool dspNewlyAdded = false;
            var dsp = recorder.gameObject.GetComponent<WebRtcAudioDsp>();
            if (dsp == null)
            {
                dsp = recorder.gameObject.AddComponent<WebRtcAudioDsp>();
                dspNewlyAdded = true;
            }
            ActiveDsp = dsp;

            ApplySettingsToActiveRecorder();

            // If recording already started before our components were added (or sample rate changed),
            // restart once so PhotonVoiceCreated() fires and attaches our RNNoise AI processor!
            if ((procNewlyAdded || dspNewlyAdded || changedSampleRate) && recorder.RecordingEnabled)
            {
                try
                {
                    recorder.RestartRecording();
                    Plugin.Log.LogInfo("Restarted Photon Voice Recorder to activate RNNoise AI audio pipeline.");
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"Could not restart Recorder immediately: {ex.Message}");
                }
            }

            UpdateStatusMessage();
        }

        private void EnsureActiveRecorder()
        {
            if (ActiveRecorder != null && ActiveRecorder.gameObject != null)
            {
                if (ActiveProcessor == null || ActiveDsp == null)
                {
                    RegisterRecorder(ActiveRecorder);
                }
                else if (ActiveRecorder.RecordingEnabled && !ActiveProcessor.IsProcessorAttached)
                {
                    // Safety net: if PhotonVoiceCreated hasn't hooked yet while recording, restart once
                    try
                    {
                        ActiveRecorder.RestartRecording();
                    }
                    catch { }
                }
                UpdateStatusMessage();
                return;
            }

            ActiveRecorder = null;
            ActiveDsp = null;
            ActiveProcessor = null;

            var recorders = FindObjectsByType<Recorder>(FindObjectsSortMode.None);
            if (recorders != null && recorders.Length > 0)
            {
                foreach (var r in recorders)
                {
                    if (r != null && r.isActiveAndEnabled)
                    {
                        RegisterRecorder(r);
                        return;
                    }
                }
            }

            StatusMessage = "Waiting for voice lobby...";
        }

        public void ApplySettingsToActiveRecorder()
        {
            if (ActiveRecorder == null) return;

            bool enabled = ModConfig.Enabled.Value;

            // Only engage legacy WebRtcAudioDsp when the user explicitly turns on one of its features
            // (so RNNoise AI receives clean unmangled 48 kHz audio by default!)
            if (ActiveDsp != null)
            {
                try
                {
                    bool anyWebRtcFeature = enabled && (
                        ModConfig.WebRtcNoiseSuppression.Value ||
                        ModConfig.VoiceActivityDetection.Value ||
                        ModConfig.AutoGainControl.Value ||
                        ModConfig.EchoCancellation.Value);

                    ActiveDsp.Bypass = !anyWebRtcFeature;
                    ActiveDsp.NoiseSuppression = enabled && ModConfig.WebRtcNoiseSuppression.Value;
                    ActiveDsp.HighPass = anyWebRtcFeature && ModConfig.HighPassFilter.Value;
                    ActiveDsp.VAD = enabled && ModConfig.VoiceActivityDetection.Value;
                    ActiveDsp.AGC = enabled && ModConfig.AutoGainControl.Value;
                    ActiveDsp.AgcCompressionGain = ModConfig.AgcCompressionGain.Value;
                    ActiveDsp.AgcTargetLevel = ModConfig.AgcTargetLevel.Value;
                    ActiveDsp.AEC = enabled && ModConfig.EchoCancellation.Value;
                    ActiveDsp.AecHighPass = enabled && ModConfig.EchoCancellation.Value;
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"Error applying WebRtcAudioDsp settings: {ex.Message}");
                }
            }

            // Apply Photon Voice Noise Gate settings (without touching TransmitEnabled so Push-to-Talk stays intact)
            if (!IsCalibrating)
            {
                bool gateOn = enabled && ModConfig.NoiseGateEnabled.Value;
                ActiveRecorder.VoiceDetection = gateOn;
                ActiveRecorder.VoiceDetectionThreshold = ModConfig.GateThreshold.Value;
                ActiveRecorder.VoiceDetectionDelayMs = ModConfig.GateHoldTimeMs.Value;
            }

            UpdateStatusMessage();
        }

        private void UpdateStatusMessage()
        {
            if (IsCalibrating) return;

            if (ActiveRecorder == null)
            {
                StatusMessage = "Waiting for voice lobby...";
                return;
            }

            if (!ModConfig.Enabled.Value)
            {
                StatusMessage = "Bypassed (Original Mic Audio)";
                return;
            }

            if (ModConfig.AiNoiseSuppression.Value)
            {
                if (ActiveProcessor != null && ActiveProcessor.IsAiActive)
                {
                    StatusMessage = $"RNNoise AI ACTIVE ({ActiveProcessor.ActiveSampleRate / 1000} kHz) + Noise Gate";
                }
                else if (!RnNoiseNative.IsAvailable)
                {
                    StatusMessage = $"RNNoise DLL error: {RnNoiseNative.LoadError}";
                }
                else
                {
                    StatusMessage = "RNNoise ready — waiting for voice stream...";
                }
            }
            else
            {
                StatusMessage = "AI off — Noise Gate + High-Pass active";
            }
        }

        public void TriggerAutoCalibrate(int durationMs = 2000)
        {
            if (ActiveRecorder == null || IsCalibrating) return;

            IsCalibrating = true;
            StatusMessage = "Calibrating... Stay quiet for 2 seconds!";
            Plugin.Log.LogInfo("Starting 2-second noise floor calibration...");

            try
            {
                ActiveRecorder.VoiceDetectorCalibrate(durationMs, calibratedThreshold =>
                {
                    IsCalibrating = false;
                    float recommended = Mathf.Clamp(calibratedThreshold * 1.15f + 0.004f, 0.005f, 0.25f);
                    ModConfig.Enabled.Value = true;
                    ModConfig.NoiseGateEnabled.Value = true;
                    ModConfig.GateThreshold.Value = recommended;
                    StatusMessage = $"Calibrated! Gate threshold set to {recommended:F3}";
                    Plugin.Log.LogInfo($"Noise gate calibrated: raw={calibratedThreshold:F4}, applied={recommended:F4}");
                });
            }
            catch (Exception ex)
            {
                IsCalibrating = false;
                StatusMessage = "Calibration failed: " + ex.Message;
                Plugin.Log.LogError($"Calibration failed: {ex}");
            }
        }

        public void SetLoopbackTest(bool enabled)
        {
            LoopbackTestEnabled = enabled;
            if (ActiveRecorder != null)
            {
                ActiveRecorder.DebugEchoMode = enabled;
            }
        }

        public float GetRawPeakLevel()
        {
            if (ActiveRecorder?.LevelMeter != null)
            {
                return Mathf.Clamp01(ActiveRecorder.LevelMeter.CurrentPeakAmp);
            }
            return 0f;
        }

        public float GetPostDspPeakLevel()
        {
            return ActiveProcessor != null ? Mathf.Clamp01(ActiveProcessor.LastProcessedPeak) : 0f;
        }

        public float GetAiVadProbability()
        {
            return ActiveProcessor != null ? Mathf.Clamp01(ActiveProcessor.LastVadProbability) : 0f;
        }

        public bool IsCurrentlyTransmitting()
        {
            return ActiveRecorder != null && ActiveRecorder.IsCurrentlyTransmitting;
        }
    }

    [HarmonyPatch(typeof(Recorder), "StartRecording")]
    internal static class RecorderStartRecordingPatch
    {
        private static void Prefix(Recorder __instance)
        {
            MicFilterManager.Instance?.RegisterRecorder(__instance);
        }
    }

    [HarmonyPatch(typeof(NetworkVoiceHandler), nameof(NetworkVoiceHandler.InitNetworkVoice))]
    internal static class NetworkVoiceHandlerPatch
    {
        private static void Postfix(NetworkVoiceHandler __instance)
        {
            if (__instance == null) return;
            var recorderField = AccessTools.Field(typeof(NetworkVoiceHandler), "m_LocalRecorder");
            if (recorderField?.GetValue(__instance) is Recorder recorder)
            {
                MicFilterManager.Instance?.RegisterRecorder(recorder);
            }
        }
    }
}
