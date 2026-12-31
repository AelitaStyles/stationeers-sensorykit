# Stationeers Sensory Kit Agent Notes

## Structure & Consumption
- Source-only MSBuild `.props` package (`StationeersSensoryKit.props`); compiles directly into consuming mods' assemblies with zero extra runtime DLLs or BepInEx assembly-version collisions.
- Requires `StationeersModKit.props`, `StationeersPrefabKit.props`, and a `LaunchPadBooster` reference.
- All sources under `src/**/*.cs` compile with `LinkBase="StationeersSensoryKit"` under namespace `Stationeers.SensoryKit`.

## Design Invariants
- Target `net48` with `LangVersion latest`; avoid nullable reference type syntax or .NET 5+ APIs so any Stationeers mod project can import it cleanly.
- **Multi-mod yield handoff:** Each consuming mod compiles its own isolated copy of the kit. A fallback mod passes a `shouldYield` probe to `SensoryHost.Initialise(...)`. `SensoryHost` delegates assembly monitoring to `ModKit.AssemblyProbe` (driven by `AppDomain.CurrentDomain.AssemblyLoad` with dynamic-assembly filtering and clean `Dispose()`), so yield detection is 100% load-order independent on both clients and headless dedicated servers with zero per-frame allocations. When uninitialised or yielded, `SensoryFeedbackController` skips visual overlay allocation, tears down any active visuals/loops once, and leaves `SensoryPatches` and network messages as no-ops.
- **Embedded audio assets:** Consuming mods embed `.wav` clips (PCM or IMA-ADPCM) under `Assets/Build/Audio/` as `<AssemblyName>.Assets.Audio.<clip>.wav`, loaded via `PrefabKit`'s `EmbeddedAssetPack`.
- **Multiplayer wire format:** `SensoryAudioMessage` is a 12-byte `LaunchPadBooster` `INetworkMessage` (scoped per-mod by `LaunchPadBooster`'s `(mod.Hash, TypeFullNameHash)` registry), rate-limited via monotonic `Stopwatch` ticks. Clear `LastRelayTicksByClientAndKind` on `WorldManager.ClearWorld` even on headless dedicated servers. `SensoryRemoteCuePlayer` uses a 4-voice spatial `AudioSource` pool so simultaneous nearby cues do not overwrite in-flight playback.
- **Headless safety:** Guard all audio, embedded asset loading, visual overlays, and camera post-processing with `GameManager.IsBatchMode`.
- **Camera restoration:** `SensoryCameraEffects` gates camera rotation offsets to standing first-person (`CanApplyCameraMotion()`) and restores `CameraColorControl` / `CameraVignette` baselines via `RestoreOverrides()` on pause, disable, vignette suppression, yield, or teardown.

## Conventions
- Tabs, file-scoped namespace `Stationeers.SensoryKit`, `// SPDX-License-Identifier: MIT` header on `.cs` files, British English in comments/docs/UI, concise XML `<summary>` docs on public types and members only.
