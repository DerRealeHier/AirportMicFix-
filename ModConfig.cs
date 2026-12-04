using System;
using BepInEx.Configuration;
using UnityEngine;

namespace AirportMicFix
{
    public static class ModConfig
    {
        // General
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<KeyCode> ToggleMenuKey;
        public static ConfigEntry<bool> ShowHudIndicator;

        // AI Noise Suppression (RNNoise Neural Network)
        public static ConfigEntry<bool> AiNoiseSuppression;
        public static ConfigEntry<float> AiStrength;
        public static ConfigEntry<bool> AiSpeechGateEnabled;
        public static ConfigEntry<float> AiSpeechGateThreshold;

        // High-Pass & Optional Legacy WebRTC DSP
        public static ConfigEntry<bool> HighPassFilter;
        public static ConfigEntry<bool> WebRtcNoiseSuppression;
        public static ConfigEntry<bool> VoiceActivityDetection;
        public static ConfigEntry<bool> AutoGainControl;
        public static ConfigEntry<int> AgcCompressionGain;
        public static ConfigEntry<int> AgcTargetLevel;
        public static ConfigEntry<bool> EchoCancellation;

        // Noise Gate (Photon Voice Recorder VoiceDetection)
        public static ConfigEntry<bool> NoiseGateEnabled;
        public static ConfigEntry<float> GateThreshold;
        public static ConfigEntry<int> GateHoldTimeMs;

        // Post-DSP Gain & Anti-Earrape Soft Limiter
        public static ConfigEntry<float> MicGain;
        public static ConfigEntry<bool> SoftLimiterEnabled;
        public static ConfigEntry<float> LimiterCeiling;

        public static event Action OnSettingsChanged;

        public static void Init(ConfigFile config)
        {
            Enabled = config.Bind(
                "1. General",
                "Enabled",
                true,
                "Master switch for AirportMicFix. Disable to pass raw mic audio through unchanged.");

            ToggleMenuKey = config.Bind(
                "1. General",
                "ToggleMenuKey",
                KeyCode.F8,
                "Key to open/close the in-game AirportMicFix tuning menu.");

            ShowHudIndicator = config.Bind(
                "1. General",
                "ShowHudIndicator",
                false,
                "Show a compact mic level & gate status indicator in the bottom-left corner.");

            // AI Noise Suppression (RNNoise)
            AiNoiseSuppression = config.Bind(
                "2. AI Noise Suppression (RNNoise)",
                "AiNoiseSuppression",
                true,
                "Neural network noise suppression (RNNoise). Eliminates jet engine, fan, AC, keyboard, and static noise EVEN WHILE TALKING.");

            AiStrength = config.Bind(
                "2. AI Noise Suppression (RNNoise)",
                "AiStrength",
                1.0f,
                new ConfigDescription("AI Noise Suppression strength (0.0 = off, 1.0 = maximum airport deletion).", new AcceptableValueRange<float>(0.0f, 1.0f)));

            AiSpeechGateEnabled = config.Bind(
                "2. AI Noise Suppression (RNNoise)",
                "AiSpeechGateEnabled",
                true,
                "Uses RNNoise's neural voice detector to smoothly mute non-speech sounds (fans, claps, typing).");

            AiSpeechGateThreshold = config.Bind(
                "2. AI Noise Suppression (RNNoise)",
                "AiSpeechGateThreshold",
                0.35f,
                new ConfigDescription("Minimum AI speech confidence (0.05 - 0.90) to keep the mic open. Higher = stricter against loud non-speech noise.", new AcceptableValueRange<float>(0.05f, 0.90f)));

            // High-Pass & Optional WebRTC DSP
            HighPassFilter = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "HighPassFilter",
                true,
                "85 Hz High-Pass Filter: cuts low-frequency rumble, wind, breathing, and desk thumps.");

            WebRtcNoiseSuppression = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "WebRtcNoiseSuppression",
                false,
                "Legacy WebRTC Noise Suppression (OFF by default because RNNoise AI works best on the raw unmangled spectrum).");

            VoiceActivityDetection = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "VoiceActivityDetection",
                false,
                "Legacy WebRTC Voice Activity Detection (optional extra stage).");

            AutoGainControl = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "AutoGainControl",
                false,
                "WebRTC Auto Gain Control (OFF by default because AGC can boost background noise).");

            AgcCompressionGain = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "AgcCompressionGain",
                9,
                new ConfigDescription("AGC compression gain in dB.", new AcceptableValueRange<int>(0, 30)));

            AgcTargetLevel = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "AgcTargetLevel",
                3,
                new ConfigDescription("AGC target peak level in dBFS below full scale.", new AcceptableValueRange<int>(0, 31)));

            EchoCancellation = config.Bind(
                "3. High-Pass & WebRTC DSP",
                "EchoCancellation",
                false,
                "WebRTC Acoustic Echo Cancellation (AEC): enable only if using speakers instead of headphones.");

            // Photon Noise Gate
            NoiseGateEnabled = config.Bind(
                "4. Noise Gate",
                "NoiseGateEnabled",
                true,
                "Enables Photon Voice's amplitude noise gate so the mic only transmits above the threshold.");

            GateThreshold = config.Bind(
                "4. Noise Gate",
                "GateThreshold",
                0.025f,
                new ConfigDescription("Noise gate activation threshold (0.000 - 0.300). Higher = blocks louder background noise.", new AcceptableValueRange<float>(0.0f, 0.3f)));

            GateHoldTimeMs = config.Bind(
                "4. Noise Gate",
                "GateHoldTimeMs",
                350,
                new ConfigDescription("How long (ms) the gate stays open after you stop speaking so words don't cut off.", new AcceptableValueRange<int>(50, 1500)));

            // Gain & Soft Limiter
            MicGain = config.Bind(
                "5. Gain and Limiter",
                "MicGain",
                1.1f,
                new ConfigDescription("Output volume multiplier after AI denoising (0.1x - 3.0x).", new AcceptableValueRange<float>(0.1f, 3.0f)));

            SoftLimiterEnabled = config.Bind(
                "5. Gain and Limiter",
                "SoftLimiterEnabled",
                true,
                "Anti-Earrape Soft Limiter: smoothly compresses extreme peaks when screaming.");

            LimiterCeiling = config.Bind(
                "5. Gain and Limiter",
                "LimiterCeiling",
                0.85f,
                new ConfigDescription("Maximum output ceiling for the soft limiter (0.20 - 1.00).", new AcceptableValueRange<float>(0.2f, 1.0f)));

            config.SettingChanged += (_, __) => NotifyChanged();
        }

        public static void NotifyChanged()
        {
            OnSettingsChanged?.Invoke();
        }

        public static void ApplyAirportPreset()
        {
            Enabled.Value = true;
            AiNoiseSuppression.Value = true;
            AiStrength.Value = 1.0f;
            AiSpeechGateEnabled.Value = true;
            AiSpeechGateThreshold.Value = 0.50f;
            HighPassFilter.Value = true;
            WebRtcNoiseSuppression.Value = false;
            VoiceActivityDetection.Value = false;
            AutoGainControl.Value = false;
            NoiseGateEnabled.Value = true;
            GateThreshold.Value = 0.035f;
            GateHoldTimeMs.Value = 350;
            MicGain.Value = 1.15f;
            SoftLimiterEnabled.Value = true;
            LimiterCeiling.Value = 0.80f;
            NotifyChanged();
        }

        public static void ApplyBalancedPreset()
        {
            Enabled.Value = true;
            AiNoiseSuppression.Value = true;
            AiStrength.Value = 1.0f;
            AiSpeechGateEnabled.Value = true;
            AiSpeechGateThreshold.Value = 0.30f;
            HighPassFilter.Value = true;
            WebRtcNoiseSuppression.Value = false;
            VoiceActivityDetection.Value = false;
            AutoGainControl.Value = false;
            NoiseGateEnabled.Value = true;
            GateThreshold.Value = 0.020f;
            GateHoldTimeMs.Value = 350;
            MicGain.Value = 1.10f;
            SoftLimiterEnabled.Value = true;
            LimiterCeiling.Value = 0.85f;
            NotifyChanged();
        }

        public static void ApplyLightPreset()
        {
            Enabled.Value = true;
            AiNoiseSuppression.Value = true;
            AiStrength.Value = 0.75f;
            AiSpeechGateEnabled.Value = false;
            HighPassFilter.Value = true;
            WebRtcNoiseSuppression.Value = false;
            VoiceActivityDetection.Value = false;
            AutoGainControl.Value = false;
            NoiseGateEnabled.Value = true;
            GateThreshold.Value = 0.012f;
            GateHoldTimeMs.Value = 400;
            MicGain.Value = 1.0f;
            SoftLimiterEnabled.Value = true;
            LimiterCeiling.Value = 0.90f;
            NotifyChanged();
        }

        public static void ApplyBypassPreset()
        {
            Enabled.Value = false;
            NotifyChanged();
        }
    }
}
