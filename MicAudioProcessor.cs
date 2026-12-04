using System;
using Photon.Voice;
using Photon.Voice.Unity;
using UnityEngine;

namespace AirportMicFix
{
    /// <summary>
    /// Unified AI Denoiser (RNNoise) + High-Pass + Neural VAD Gate + Gain + Soft Limiter for short[] PCM streams.
    /// </summary>
    public sealed class AirportMicShortProcessor : IProcessor<short>
    {
        private readonly RnNoiseStreamProcessor _rnNoise;
        private float[] _workBuf = Array.Empty<float>();

        public volatile float LastPeakNormalized;
        public float LastVadProbability => _rnNoise?.LastVadProbability ?? 0f;
        public bool IsAiActive => _rnNoise != null && _rnNoise.IsNativeReady;

        public AirportMicShortProcessor(int sampleRate)
        {
            _rnNoise = new RnNoiseStreamProcessor(sampleRate);
        }

        public short[] Process(short[] buf)
        {
            if (buf == null || buf.Length == 0) return buf;

            const float invScale = 1.0f / 32768.0f;
            bool enabled = ModConfig.Enabled.Value;

            if (!enabled)
            {
                float rawPeak = 0f;
                for (int i = 0; i < buf.Length; i++)
                {
                    float a = Math.Abs(buf[i] * invScale);
                    if (a > rawPeak) rawPeak = a;
                }
                LastPeakNormalized = rawPeak;
                return buf;
            }

            if (_workBuf.Length < buf.Length)
            {
                _workBuf = new float[buf.Length];
            }

            for (int i = 0; i < buf.Length; i++)
            {
                _workBuf[i] = buf[i] * invScale;
            }

            // 1. High-Pass + RNNoise AI Noise Suppression + Neural Speech Gate
            _rnNoise.ProcessInPlace(_workBuf, buf.Length);

            // 2. Output Gain + Anti-Earrape Soft Limiter
            float gain = ModConfig.MicGain.Value;
            bool useLimiter = ModConfig.SoftLimiterEnabled.Value;
            float ceiling = Mathf.Clamp(ModConfig.LimiterCeiling.Value, 0.2f, 1.0f);
            float peak = 0f;

            for (int i = 0; i < buf.Length; i++)
            {
                float sample = _workBuf[i] * gain;
                if (useLimiter)
                {
                    sample = (float)Math.Tanh(sample / ceiling) * ceiling;
                }
                else
                {
                    sample = Mathf.Clamp(sample, -1.0f, 1.0f);
                }

                int scaled = (int)Math.Round(sample * 32767.0f);
                if (scaled > short.MaxValue) scaled = short.MaxValue;
                else if (scaled < short.MinValue) scaled = short.MinValue;
                buf[i] = (short)scaled;

                float abs = sample < 0f ? -sample : sample;
                if (abs > peak) peak = abs;
            }

            LastPeakNormalized = peak;
            return buf;
        }

        public void Dispose()
        {
            _rnNoise?.Dispose();
        }
    }

    /// <summary>
    /// Unified AI Denoiser (RNNoise) + High-Pass + Neural VAD Gate + Gain + Soft Limiter for float[] streams.
    /// </summary>
    public sealed class AirportMicFloatProcessor : IProcessor<float>
    {
        private readonly RnNoiseStreamProcessor _rnNoise;

        public volatile float LastPeakNormalized;
        public float LastVadProbability => _rnNoise?.LastVadProbability ?? 0f;
        public bool IsAiActive => _rnNoise != null && _rnNoise.IsNativeReady;

        public AirportMicFloatProcessor(int sampleRate)
        {
            _rnNoise = new RnNoiseStreamProcessor(sampleRate);
        }

        public float[] Process(float[] buf)
        {
            if (buf == null || buf.Length == 0) return buf;

            bool enabled = ModConfig.Enabled.Value;
            if (!enabled)
            {
                float rawPeak = 0f;
                for (int i = 0; i < buf.Length; i++)
                {
                    float a = buf[i] < 0f ? -buf[i] : buf[i];
                    if (a > rawPeak) rawPeak = a;
                }
                LastPeakNormalized = rawPeak;
                return buf;
            }

            // 1. High-Pass + RNNoise AI Noise Suppression + Neural Speech Gate
            _rnNoise.ProcessInPlace(buf, buf.Length);

            // 2. Output Gain + Anti-Earrape Soft Limiter
            float gain = ModConfig.MicGain.Value;
            bool useLimiter = ModConfig.SoftLimiterEnabled.Value;
            float ceiling = Mathf.Clamp(ModConfig.LimiterCeiling.Value, 0.2f, 1.0f);
            float peak = 0f;

            for (int i = 0; i < buf.Length; i++)
            {
                float sample = buf[i] * gain;
                if (useLimiter)
                {
                    sample = (float)Math.Tanh(sample / ceiling) * ceiling;
                }
                else
                {
                    sample = Mathf.Clamp(sample, -1.0f, 1.0f);
                }

                buf[i] = sample;

                float abs = sample < 0f ? -sample : sample;
                if (abs > peak) peak = abs;
            }

            LastPeakNormalized = peak;
            return buf;
        }

        public void Dispose()
        {
            _rnNoise?.Dispose();
        }
    }

    /// <summary>
    /// Attached to the Photon Voice Recorder's GameObject so Photon Voice automatically invokes
    /// PhotonVoiceCreated / PhotonVoiceRemoved via Unity SendMessage.
    /// </summary>
    public sealed class AirportMicProcessorComponent : MonoBehaviour
    {
        private AirportMicShortProcessor _shortProc;
        private AirportMicFloatProcessor _floatProc;

        public int ActiveSampleRate { get; private set; }

        public bool IsProcessorAttached => _shortProc != null || _floatProc != null;

        public bool IsAiActive => (_shortProc != null && _shortProc.IsAiActive) || (_floatProc != null && _floatProc.IsAiActive);

        public float LastProcessedPeak
        {
            get
            {
                if (_shortProc != null) return _shortProc.LastPeakNormalized;
                if (_floatProc != null) return _floatProc.LastPeakNormalized;
                return 0f;
            }
        }

        public float LastVadProbability
        {
            get
            {
                if (_shortProc != null) return _shortProc.LastVadProbability;
                if (_floatProc != null) return _floatProc.LastVadProbability;
                return 0f;
            }
        }

        private void PhotonVoiceCreated(PhotonVoiceCreatedParams p)
        {
            int sr = p.Voice != null ? p.Voice.Info.SamplingRate : 48000;
            ActiveSampleRate = sr;

            if (p.Voice is LocalVoiceAudioShort voiceShort)
            {
                _shortProc?.Dispose();
                _floatProc?.Dispose();
                _shortProc = new AirportMicShortProcessor(sr);
                _floatProc = null;
                voiceShort.AddPostProcessor(_shortProc);
                Plugin.Log.LogInfo($"Attached RNNoise AI + Limiter to LocalVoiceAudioShort @ {sr} Hz (AI ready={_shortProc.IsAiActive}).");
            }
            else if (p.Voice is LocalVoiceAudioFloat voiceFloat)
            {
                _shortProc?.Dispose();
                _floatProc?.Dispose();
                _floatProc = new AirportMicFloatProcessor(sr);
                _shortProc = null;
                voiceFloat.AddPostProcessor(_floatProc);
                Plugin.Log.LogInfo($"Attached RNNoise AI + Limiter to LocalVoiceAudioFloat @ {sr} Hz (AI ready={_floatProc.IsAiActive}).");
            }
        }

        private void PhotonVoiceRemoved()
        {
            _shortProc?.Dispose();
            _floatProc?.Dispose();
            _shortProc = null;
            _floatProc = null;
        }

        private void OnDestroy()
        {
            PhotonVoiceRemoved();
        }
    }
}
