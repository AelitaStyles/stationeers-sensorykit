# Stationeers Sensory Kit

Source-only MSBuild package for Stationeers BepInEx / StationeersLaunchPad mods providing 3-stage physiological and Droid sensory feedback: cardiac BPM simulation, 4-channel audio arbitration, scene-space visual overlays, 3D multiplayer audio cues, and load-order-independent companion yielding.

## Usage

Import alongside `StationeersModKit.props` and `StationeersPrefabKit.props` in your `.csproj`:

```xml
<Import Project="../stationeers-sensorykit/StationeersSensoryKit.props" />
```

Call once in `Awake()`:

```csharp
SensoryHost.Initialise(Log, Config, Lifecycle, BoosterMod, shouldYield: null);
```

Optional embedded `.wav` clips live under `Assets/Build/Audio/` (resource name `<AssemblyName>.Assets.Audio.<clip>.wav`, loaded via `PrefabKit.EmbeddedAssetPack`). Missing clips fall back to procedural synthesis (heartbeat, Geiger clicks, comms beeps, opt-in tinnitus).

## Modules

- **`Core`** (`SensoryHost`, `SensoryFeedbackController`): Entry point, `AssemblyProbe`-driven companion yielding, and runtime coordinator.
- **`Visuals`** (`SensoryVisualOverlay`, `SensoryCameraEffects`): 5-channel scene-space visual overlays, radiation CMOS/phosphene flashes, and camera colour/vignette/motion overrides.
- **`Audio`** (`SensoryAudioBundle`, `SensoryAudioMixers`, `SensoryAudioController`, `SensoryAudioAcoustics`, `SensoryAudioResources`, `SensoryRemoteCuePlayer`, `SensoryProceduralAudio`): Embedded `.wav` loader, Stationeers mixer resolution, 4-channel audio arbitration, 3D occluded remote playback, and procedural PCM synthesis.
- **`Simulation`** (`CardiacBpmModel`, `SensoryCurves`, `SensoryState`, `PlayerStateHelper`, `PlayerStormAndBpmHelper`): Cardiac BPM model, asymmetric symptom hysteresis curves, per-frame physiological/Droid tracker, and helmet/suit/optics/storm queries.
- **`Networking`** (`SensoryNetwork`, `SensoryAudioMessage`, `SensoryAudioCodec`): 12-byte `LaunchPadBooster` cue broadcast (via `ModKit`'s `SendToPeers`) with server ownership checks and rate limiting.
- **`UI`** (`EcgWaveformGraphic`): Vector oscilloscope rendering live Human, Zrilian, and Droid waveforms.
- **`Config` & `Patches`** (`SensoryConfig`, `SensoryPatches`): `[Sensory]` / `[Sensory.Custom]` BepInEx config and vanilla breathing/vocal arbitration patches.

## Contributing

AI tools assist with C# coding only; design, review, and in-game testing are human-led.

## Licence

[MIT Licence](LICENSE).
