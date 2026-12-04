using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace AirportMicFix
{
    internal static class RnNoiseNative
    {
        public const int FrameSize48k = 480; // 10ms at 48 kHz

        public static bool IsAvailable { get; private set; }
        public static string LoadError { get; private set; } = string.Empty;

        private static bool _initialized;
        private static readonly object _initLock = new object();

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("rnnoise", CallingConvention = CallingConvention.Cdecl)]
        internal static extern IntPtr rnnoise_create(IntPtr model);

        [DllImport("rnnoise", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void rnnoise_destroy(IntPtr state);

        [DllImport("rnnoise", CallingConvention = CallingConvention.Cdecl)]
        internal static extern float rnnoise_process_frame(IntPtr state, float[] dataOut, float[] dataIn);

        public static bool EnsureLoaded()
        {
            if (_initialized) return IsAvailable;

            lock (_initLock)
            {
                if (_initialized) return IsAvailable;
                _initialized = true;

                try
                {
                    string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
                    string[] candidates =
                    {
                        Path.Combine(asmDir, "rnnoise.dll"),
                        Path.Combine(asmDir, "native", "rnnoise.dll"),
                        Path.Combine(asmDir, "x64", "rnnoise.dll")
                    };

                    string loadedPath = null;
                    foreach (string path in candidates)
                    {
                        if (File.Exists(path))
                        {
                            IntPtr handle = LoadLibrary(path);
                            if (handle != IntPtr.Zero)
                            {
                                loadedPath = path;
                                break;
                            }
                            else
                            {
                                int err = Marshal.GetLastWin32Error();
                                LoadError = $"LoadLibrary('{path}') failed (Win32 error {err})";
                            }
                        }
                    }

                    // Smoke-test creating & destroying a denoiser state
                    IntPtr testState = rnnoise_create(IntPtr.Zero);
                    if (testState == IntPtr.Zero)
                    {
                        IsAvailable = false;
                        if (string.IsNullOrEmpty(LoadError))
                        {
                            LoadError = "rnnoise_create returned null.";
                        }
                        Plugin.Log.LogError($"RNNoise failed to initialize: {LoadError}");
                        return false;
                    }

                    rnnoise_destroy(testState);
                    IsAvailable = true;
                    LoadError = string.Empty;
                    Plugin.Log.LogInfo($"RNNoise AI Noise Suppression loaded successfully ({loadedPath ?? "system PATH"}).");
                    return true;
                }
                catch (Exception ex)
                {
                    IsAvailable = false;
                    LoadError = ex.Message;
                    Plugin.Log.LogError($"Failed to load rnnoise.dll: {ex}");
                    return false;
                }
            }
        }
    }

    /// <summary>
    /// Stateful 2nd-order Butterworth High-Pass Filter (85 Hz) + RNNoise AI Denoiser + Smooth Neural VAD Gate.
    /// Expects mono float samples in [-1.0, 1.0].
    /// </summary>
    internal sealed class RnNoiseStreamProcessor : IDisposable
    {
        private readonly int _sampleRate;
        private IntPtr _state;
        private bool _disposed;

        // 2nd-order Butterworth HPF state (85 Hz)
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;

        // RNNoise 480-sample working buffers (RNNoise expects float values scaled to [-32768, 32767])
        private readonly float[] _rnIn = new float[RnNoiseNative.FrameSize48k];
        private readonly float[] _rnOut = new float[RnNoiseNative.FrameSize48k];

        // Ring/FIFO buffers for non-multiple-of-480 or resampled streams
        private readonly float[] _inFifo = new float[4096];
        private int _inFifoCount;
        private readonly float[] _outFifo = new float[4096];
        private int _outFifoCount;

        // Smooth Neural VAD gate state
        private float _vadGain = 1.0f;
        private int _vadHoldSamplesRemaining;

        public volatile float LastVadProbability;

        public RnNoiseStreamProcessor(int sampleRate)
        {
            _sampleRate = sampleRate > 0 ? sampleRate : 48000;

            if (RnNoiseNative.EnsureLoaded())
            {
                _state = RnNoiseNative.rnnoise_create(IntPtr.Zero);
            }

            // Compute 2nd-order Butterworth High-Pass Filter coefficients at 85 Hz
            double fc = 85.0;
            double k = Math.Tan(Math.PI * fc / _sampleRate);
            double norm = 1.0 / (1.0 + Math.Sqrt(2.0) * k + k * k);
            _b0 = (float)(1.0 * norm);
            _b1 = (float)(-2.0 * norm);
            _b2 = (float)(1.0 * norm);
            _a1 = (float)(2.0 * (k * k - 1.0) * norm);
            _a2 = (float)((1.0 - Math.Sqrt(2.0) * k + k * k) * norm);
        }

        public bool IsNativeReady => _state != IntPtr.Zero && !_disposed;

        public void ProcessInPlace(float[] samples, int count)
        {
            if (samples == null || count <= 0) return;

            bool hpfEnabled = ModConfig.HighPassFilter.Value;
            bool aiEnabled = ModConfig.AiNoiseSuppression.Value && IsNativeReady;

            // 1. Optional 85 Hz High-Pass Filter (kills low wind/rumble/breathing before AI)
            if (hpfEnabled)
            {
                for (int i = 0; i < count; i++)
                {
                    float x0 = samples[i];
                    float y0 = _b0 * x0 + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
                    _x2 = _x1;
                    _x1 = x0;
                    _y2 = _y1;
                    _y1 = y0;
                    samples[i] = y0;
                }
            }

            if (!aiEnabled)
            {
                LastVadProbability = 1.0f;
                return;
            }

            // 2. Fast zero-latency path: 48 kHz and exact multiple of 480 samples (standard Photon Voice 10/20/40/60ms!)
            if (_sampleRate == 48000 && (count % RnNoiseNative.FrameSize48k) == 0 && _inFifoCount == 0 && _outFifoCount == 0)
            {
                for (int offset = 0; offset < count; offset += RnNoiseNative.FrameSize48k)
                {
                    ProcessExact480Frame(samples, offset);
                }
                return;
            }

            // 3. General path: resample to 48 kHz if needed + FIFO chunking into 480-sample frames
            ProcessBufferedAndResampled(samples, count);
        }

        private void ProcessExact480Frame(float[] buf, int offset)
        {
            const float toPcm = 32768.0f;
            const float fromPcm = 1.0f / 32768.0f;

            for (int i = 0; i < RnNoiseNative.FrameSize48k; i++)
            {
                _rnIn[i] = buf[offset + i] * toPcm;
            }

            float vad = RnNoiseNative.rnnoise_process_frame(_state, _rnOut, _rnIn);
            LastVadProbability = vad;

            ApplyMixAndNeuralVad(buf, offset, _rnOut, fromPcm, vad);
        }

        private void ApplyMixAndNeuralVad(float[] dryAndDest, int offset, float[] rnOutPcm, float fromPcm, float vadProb)
        {
            float strength = Math.Max(0f, Math.Min(1f, ModConfig.AiStrength.Value));
            bool useAiVad = ModConfig.AiSpeechGateEnabled.Value;
            float vadThresh = ModConfig.AiSpeechGateThreshold.Value;

            // Update smooth Neural VAD gate (250ms hold = 12000 samples at 48kHz)
            int holdSamples = (int)(ModConfig.GateHoldTimeMs.Value * 48.0f);
            if (!useAiVad || vadProb >= vadThresh)
            {
                _vadHoldSamplesRemaining = holdSamples;
            }

            float targetGain = (!useAiVad || _vadHoldSamplesRemaining > 0) ? 1.0f : 0.0f;
            // Fast 5ms attack, smooth 40ms release so words never click or cut harshly
            float attackCoeff = 1.0f / 240.0f;
            float releaseCoeff = 1.0f / 1920.0f;

            for (int i = 0; i < RnNoiseNative.FrameSize48k; i++)
            {
                if (_vadHoldSamplesRemaining > 0)
                {
                    _vadHoldSamplesRemaining--;
                    targetGain = 1.0f;
                }
                else if (useAiVad)
                {
                    targetGain = 0.0f;
                }

                if (_vadGain < targetGain)
                {
                    _vadGain += attackCoeff;
                    if (_vadGain > targetGain) _vadGain = targetGain;
                }
                else if (_vadGain > targetGain)
                {
                    _vadGain -= releaseCoeff;
                    if (_vadGain < targetGain) _vadGain = targetGain;
                }

                float wet = rnOutPcm[i] * fromPcm;
                float dry = dryAndDest[offset + i];
                float mixed = dry + (wet - dry) * strength;
                dryAndDest[offset + i] = mixed * _vadGain;
            }
        }

        private void ProcessBufferedAndResampled(float[] samples, int count)
        {
            const float toPcm = 32768.0f;
            const float fromPcm = 1.0f / 32768.0f;

            // Upsample/resample incoming block to 48 kHz and append to _inFifo
            double ratio = 48000.0 / _sampleRate;
            int upCount = Math.Max(1, (int)Math.Round(count * ratio));

            if (_inFifoCount + upCount > _inFifo.Length)
            {
                _inFifoCount = 0;
                _outFifoCount = 0;
            }

            for (int i = 0; i < upCount; i++)
            {
                double srcPos = i / ratio;
                int idx0 = (int)srcPos;
                int idx1 = Math.Min(idx0 + 1, count - 1);
                float frac = (float)(srcPos - idx0);
                _inFifo[_inFifoCount++] = samples[idx0] + (samples[idx1] - samples[idx0]) * frac;
            }

            // Process every full 480-sample chunk through RNNoise
            while (_inFifoCount >= RnNoiseNative.FrameSize48k)
            {
                for (int i = 0; i < RnNoiseNative.FrameSize48k; i++)
                {
                    _rnIn[i] = _inFifo[i] * toPcm;
                }

                float vad = RnNoiseNative.rnnoise_process_frame(_state, _rnOut, _rnIn);
                LastVadProbability = vad;

                // Apply mix + neural VAD directly onto _inFifo[0..480]
                ApplyMixAndNeuralVad(_inFifo, 0, _rnOut, fromPcm, vad);

                if (_outFifoCount + RnNoiseNative.FrameSize48k <= _outFifo.Length)
                {
                    Array.Copy(_inFifo, 0, _outFifo, _outFifoCount, RnNoiseNative.FrameSize48k);
                    _outFifoCount += RnNoiseNative.FrameSize48k;
                }

                _inFifoCount -= RnNoiseNative.FrameSize48k;
                if (_inFifoCount > 0)
                {
                    Array.Copy(_inFifo, RnNoiseNative.FrameSize48k, _inFifo, 0, _inFifoCount);
                }
            }

            // Downsample back to original count if enough output is ready
            if (_outFifoCount >= upCount)
            {
                for (int i = 0; i < count; i++)
                {
                    double srcPos = i * ratio;
                    int idx0 = Math.Min((int)srcPos, upCount - 1);
                    int idx1 = Math.Min(idx0 + 1, upCount - 1);
                    float frac = (float)(srcPos - idx0);
                    samples[i] = _outFifo[idx0] + (_outFifo[idx1] - _outFifo[idx0]) * frac;
                }

                _outFifoCount -= upCount;
                if (_outFifoCount > 0)
                {
                    Array.Copy(_outFifo, upCount, _outFifo, 0, _outFifoCount);
                }
            }
            else
            {
                // First 10ms warmup frame: output silence rather than leaking raw airport noise
                Array.Clear(samples, 0, count);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_state != IntPtr.Zero)
            {
                RnNoiseNative.rnnoise_destroy(_state);
                _state = IntPtr.Zero;
            }
        }
    }
}
