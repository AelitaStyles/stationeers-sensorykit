# Stationeers Sensory Kit Agent Notes

## Structure & Consumption
- Source-only MSBuild `.props` package (`StationeersSensoryKit.props`); compiles directly into consuming mods' assemblies with zero extra runtime DLLs or BepInEx assembly-version collisions.
- Requires `StationeersModKit.props`, `StationeersPrefabKit.props`, and a `LaunchPadBooster` reference.
- All sources under `src/**/*.cs` compile with `LinkBase="StationeersSensoryKit"` under namespace `Stationeers.SensoryKit`.

## Design Invariants
- Target `net48` with `LangVersion latest`; avoid nullable reference type syntax or .NET 5+ APIs so any Stationeers mod project can import it cleanly.
- **Multi-mod yield handoff:** Each consuming mod compiles its own isolated copy of the kit. A fallback mod passes a `shouldYield` probe to `SensoryHost.Initialise(...)`. `SensoryHost` listens to `AppDomain.CurrentDomain.AssemblyLoad` (setting a volatile dirty flag) so yield detection is 100% load-order independent with zero per-frame allocations. When yielded, `SensoryFeedbackController` skips visual overlay allocation, tears down any active visuals/loops once, and leaves `SensoryPatches` as no-ops.
- **AssetBundle sharing:** Consuming mods may embed `<AssemblyName>.Assets.<assemblyname lower case>.assets`. `SensoryAudioBundle` delegates to `PrefabKit`'s `EmbeddedBundleHandle` with sentinel clip `"heartbeat_s1"`, so two mods shipping the same audio bundle reuse the already-loaded bundle without Unity CAB collisions and only the owning mod unloads it on teardown.
- **Multiplayer wire format:** `SensoryAudioMessage` is a 12-byte `LaunchPadBooster` `INetworkMessage` (scoped per-mod by `LaunchPadBooster`'s `(mod.Hash, TypeFullNameHash)` registry). Clear `LastRelayTimeByHostAndKind` on `WorldManager.ClearWorld` even on headless dedicated servers.
- **Headless safety:** Guard all audio, AssetBundle loading, visual overlays, and camera post-processing with `GameManager.IsBatchMode`.
- **Camera restoration:** `SensoryVisualOverlay` gates camera rotation offsets to standing first-person (`CanApplyCameraMotion()`) and restores `CameraColorControl` / `CameraVignette` baselines via `RestoreCameraOverrides()` on pause, disable, yield, or teardown.

## Conventions
- Tabs, file-scoped namespace `Stationeers.SensoryKit`, `// SPDX-License-Identifier: MIT` header on `.cs` files, British English in comments/docs/UI, concise XML `<summary>` docs on all types and methods.
