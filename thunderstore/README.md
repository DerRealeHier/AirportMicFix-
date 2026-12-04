# AirportMicFix

Stop your friends' microphones from sounding like a jet engine at Frankfurt Airport — **even while they are talking**.

**AirportMicFix** brings real-time **RNNoise AI Noise Suppression** (the same open-source neural network used by OBS & PipeWire) directly into Content Warning's Photon Voice microphone pipeline, along with an **85 Hz High-Pass Filter**, **Neural Speech Gate**, **Noise Gate + Auto-Calibrator**, **Anti-Earrape Soft Limiter**, and a live **in-game tuning menu** (`F8`).

> **Client-side mod (sender side):** The player with the noisy microphone installs this mod so their voice is cleaned up by AI *before* it gets sent over Photon Voice. Other players in the lobby don't need to install anything to hear the clean audio!

## Features

- **RNNoise AI Noise Suppression (Neural Network)**: Separates human voice from jet-engine / PC fan / AC / static / keyboard noise in real time — **even while talking**.
- **AI Speech Gate (Neural VAD)**: Uses RNNoise's voice confidence score to smoothly mute non-speech noise bursts.
- **85 Hz High-Pass Filter**: Cuts low-frequency wind, breathing, and desk thumps before AI processing.
- **Photon Noise Gate + 2-Second Auto-Calibrate**: Blocks idle background noise automatically.
- **Anti-Earrape Soft Limiter**: Smoothly tames screaming peaks without harsh digital clipping.
- **In-Game Tuning Overlay (`F8`)**:
  - Live Mic Level Meter + live **AI Speech Detection** bar
  - 1-click presets: **Airport / Jet**, **Balanced**, **Light**, **Bypass**
  - **Test My Mic (Loopback)** toggle so you can hear your own AI-cleaned mic live

## Quick Setup (In-Game)

1. Join a lobby in Content Warning.
2. Press **`F8`** to open **AirportMicFix**.
3. Confirm status says **`RNNoise AI ACTIVE (48 kHz)`**.
4. Click **"Airport / Jet"** (for extreme fan/airport mics) or **"Balanced"**.
5. Optional: Click **"Auto-Calibrate Noise Floor (Stay Quiet 2s)"** and test with **"Test My Mic"**.
