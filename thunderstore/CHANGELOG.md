# Changelog

## 1.1.0
- **Added real-time RNNoise AI Noise Suppression (`rnnoise.dll`)!** Removes jet engine, PC fan, AC, keyboard, and static noise **even while talking** (just like OBS / Discord AI noise suppression).
- Automatically upgrades Photon Voice `Recorder` to **48 kHz** for native zero-latency RNNoise processing (with automatic fallback resampling for any other rate).
- Added **AI Speech Gate (Neural VAD)** with live AI Speech Confidence bar in the `F8` menu and smooth attack/release.
- Added built-in **85 Hz 2nd-order Butterworth High-Pass Filter** before AI denoising.
- Disabled legacy WebRTC AGC & WebRTC NS by default (AGC was boosting background noise; legacy WebRTC DSP is still available under Advanced).

## 1.0.0
- Initial release with WebRTC DSP, Photon Noise Gate, Auto-Calibrate, Soft Limiter, and `F8` overlay.
