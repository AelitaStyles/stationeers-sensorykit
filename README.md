# Stationeers Sensory Kit

Zero-dependency source package for Stationeers BepInEx / StationeersLaunchPad mods providing progressive 3-stage physiological and Droid sensory feedback: cardiac BPM simulation, 4-channel audio arbitration, scene-space visual symptom overlays, 3D multiplayer audio cues, and load-order-independent companion-mod yielding.

## Usage

Import in your mod's `.csproj` (alongside `StationeersModKit.props` and `StationeersPrefabKit.props`):

```xml
<Import Project="../stationeers-sensorykit/StationeersSensoryKit.props" />
```

Wire into your plugin's `Awake()`:

```csharp
SensoryHost.Initialise(Log, Config, Lifecycle, BoosterMod, shouldYield: null);
```

Consuming mods may ship an optional embedded audio AssetBundle at `<AssemblyName>.Assets.<assemblyname lower case>.assets`. When absent, procedural fallbacks cover heartbeat, Geiger clicks, comms beeps, and opt-in tinnitus.

## Modules

- **`Core`** (`SensoryHost`, `SensoryFeedbackController`, `SensoryVisualOverlay`): Entry point, load-order-independent companion yielding, runtime coordinator, and 5-channel scene-space visual symptom overlays.
- **`Audio`** (`SensoryAudioBundle`, `SensoryAudioMixers`, `SensoryAudioController`, `SensoryProceduralAudio`): Shared CAB-safe AssetBundle loader (via `PrefabKit.EmbeddedBundleHandle`), Stationeers mixer-group resolution, 4-channel vocal/visceral/surface/electronics audio arbitration, 3D atmospheric/occluded remote cue playback, and procedural PCM synthesis.
- **`Simulation`** (`CardiacBpmModel`, `SensoryCurves`, `SensoryState`, `PlayerStateHelper`): Pure-maths cardiac BPM model, asymmetric symptom hysteresis curves, per-frame physiological/Droid tracker, and shared helmet/suit/optics/storm queries.
- **`Networking`** (`SensoryNetwork`, `SensoryAudioMessage`, `SensoryAudioCodec`): 12-byte `LaunchPadBooster` multiplayer cue broadcast (dispatched via `ModKit`'s `SendToPeers`) with server ownership validation and rate limiting.
- **`Config` & `Patches`** (`SensoryConfig`, `SensoryPatches`): Shared `[Sensory]` / `[Sensory.Custom]` BepInEx configuration and vanilla breathing/vocal-tract arbitration patches.

## Contributing

AI tools are used for C# coding assistance only; design, review, and in-game testing are human-led.

## Licence

[MIT License](LICENSE).
