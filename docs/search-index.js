/* Auto-generated static search index for local file:// and GitHub Pages docs. */
window.DOCS_INDEX = [
	{
		"title": "SensoryAudioMixers",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Resolves and caches Stationeers' SFX (falling back to Master or StatusUpdates.Instance.Audio), External, and Occluded AudioMixerGroups."
	},
	{
		"title": "Sfx / External / Occluded",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Lazily resolves and returns the corresponding mixer group."
	},
	{
		"title": "EnsureResolved()",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Populates cached references from AudioManager.MixerGroups; returns true once Sfx is resolved."
	},
	{
		"title": "Reset()",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Clears cached mixer references on world unload or shutdown."
	},
	{
		"title": "SensoryAudioBundle",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-bundle",
		"summary": "Loads and caches embedded .wav clips (PCM or IMA-ADPCM) via Stationeers.PrefabKit.EmbeddedAssetPack. Exposes GetClip(string) and Unload()."
	},
	{
		"title": "SensoryAudioController & Audio Helpers",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Four-channel audio arbiter (Single Vocal Tract, Visceral BPM Heartbeat/Tinnitus, Physical Surface Contact, Electronics/Geiger/Droid) with resource, acoustic, 3D remote, and procedural helpers."
	},
	{
		"title": "SensoryAudioController",
		"page": "Audio, Simulation & Networking · SensoryAudioController & Audio Helpers",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Arbitrates local 2D sources across all four channels; exposes ShouldHoldBreathAudio, TryConsumePendingVocalCue(Human), TriggerCommsCrackle, PlayCommsRadioBeep, PlayColdBootAudio, and PlayRemoteCue."
	},
	{
		"title": "SensoryAudioResources",
		"page": "Audio, Simulation & Networking · SensoryAudioController & Audio Helpers",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Loads and caches bundle and procedural AudioClips, preloads via clip.LoadAudioData(), assigns SFX/External/Occluded mixers, resolves cough pools and remote cue variants, and disposes procedural clips."
	},
	{
		"title": "SensoryAudioAcoustics",
		"page": "Audio, Simulation & Networking · SensoryAudioController & Audio Helpers",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Atmospheric propagation (FullAtmosPressureKpa = 3.0f, VacuumCutoffKpa = 0.20f), vacuum-gap midpoint pressure sampling, helium pitch, closed-helmet muffling, and OcclusionLayerMask raycasts."
	},
	{
		"title": "SensoryRemoteCuePlayer",
		"page": "Audio, Simulation & Networking · SensoryAudioController & Audio Helpers",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "3D logarithmic remote audio host (18 m max range) routing cues to Occluded or External mixers via SensoryAudioAcoustics."
	},
	{
		"title": "SensoryProceduralAudio",
		"page": "Audio, Simulation & Networking · SensoryAudioController & Audio Helpers",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Synthesises 44.1 kHz (SampleRate = 44100) mono PCM clips for Geiger-Müller clicks, click-free 1.0 s dual-sine tinnitus loops, S1/S2 fallback heartbeats, VHF two-tone beeps, and Quindar PTT release pips."
	},
	{
		"title": "Simulation & State",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#simulation",
		"summary": "Pure-maths cardiac BPM model, 3-stage symptom hysteresis curves, physiological/Droid state tracking, and shared player/storm queries."
	},
	{
		"title": "CardiacBpmModel & OrganicBpmInputs",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Pure-maths heart-rate model (GetRestingBpm, ComputeOrganicTargetBpm, StepBpm) driven by exertion, stress, G-load, trauma, hypoxia, toxins, suit leaks, dehydration, acute hits, and thermal response."
	},
	{
		"title": "SensoryCurves",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Pure 3-stage symptom curves with asymmetric hysteresis (SmoothSymptom), ComputeDamageSpikes, SafeN2OKpaHuman/SafeN2OKpaZrilian, Droid strain targets, and ComputeBeatTiming."
	},
	{
		"title": "SensoryStateTracker & SensorySnapshot",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Per-frame physiological, Droid, and worn-gear damage tracker emitting an immutable SensorySnapshot."
	},
	{
		"title": "PlayerStateHelper",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Queries for helmet seal, suit power and emergency suits, powered SensorLenses, peak organ damage, Droid reserve capacitor, handheld aux battery, battery damage, liquid submersion, and storm/BPM forwarding."
	},
	{
		"title": "PlayerStormAndBpmHelper",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Evaluates outdoor storm exposure with suit wind/radiation shielding (TryGetStormExposure) and samples live Human inputs for CardiacBpmModel (ComputeOrganicTargetBpm)."
	},
	{
		"title": "Multiplayer Networking",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "Broadcasts external cues (DryCough, ColdShiver, BruteHit, BurnSizzle, DroidServo, DroidFault) as a 12-byte LaunchPadBooster INetworkMessage with server ownership checks and 0.18 s rate limiting."
	},
	{
		"title": "SensoryCueKind",
		"page": "Audio, Simulation & Networking · Multiplayer Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "byte enum: None, DryCough, ColdShiver, BruteHit, BurnSizzle, DroidServo, DroidFault."
	},
	{
		"title": "SensoryAudioMessage",
		"page": "Audio, Simulation & Networking · Multiplayer Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "INetworkMessage with EntityId, CueKind, Variant, PitchByte, VolumeByte; implements Serialize, Deserialize, Process(long clientId), and ClearSessionState()."
	},
	{
		"title": "SensoryAudioCodec",
		"page": "Audio, Simulation & Networking · Multiplayer Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "Wire quantisation: EncodePitch/DecodePitch ([0.5, 1.5]), EncodeVolume/DecodeVolume ([0, 1]), and validated DecodeCueKind(byte)."
	},
	{
		"title": "SensoryNetwork",
		"page": "Audio, Simulation & Networking · Multiplayer Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "Register(Mod) registers SensoryAudioMessage; SendAudio(long, SensoryCueKind, byte, float, float) encodes and broadcasts via SendToPeers()."
	},
	{
		"title": "Harmony Patches (SensoryPatches)",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#patches",
		"summary": "Patches Human.UpdateBreathingAudio, Human.UpdateBreathingState, and Human.PlayBreathAudio for metabolic-stress calming, thermal breathing, and single-airway vocal arbitration."
	},
	{
		"title": "SensoryHost",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-host",
		"summary": "Wires config binding, LaunchPadBooster message registration, ModLifecycle world-clear and shutdown hooks, companion yielding, and SensoryFeedbackController."
	},
	{
		"title": "Initialise(ManualLogSource log, ConfigFile config, ModLifecycle lifecycle, Mod mod, Func<bool> shouldYield = null)",
		"page": "Host, Config & Visuals · SensoryHost",
		"href": "./host-config.html#sensory-host",
		"summary": "Binds SensoryConfig, registers SensoryAudioMessage on mod.Networking, hooks OnClearWorld and OnShutdown on lifecycle, subscribes to AppDomain.AssemblyLoad, and spawns SensoryFeedbackController."
	},
	{
		"title": "internal bool IsYielded",
		"page": "Host, Config & Visuals · SensoryHost",
		"href": "./host-config.html#sensory-host",
		"summary": "Volatile flag set when a companion mod owns sensory audio and visuals, keeping this copy idle."
	},
	{
		"title": "SensoryPreset & SensoryConfig",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-config",
		"summary": "Shared [Sensory] and [Sensory.Custom] BepInEx config. Presets: Off, Accessible, Standard, FullImmersion, AudioOnly, VisualOnly, Custom."
	},
	{
		"title": "ActiveSensoryPreset, SensoryAudioVolume, SensoryVisualIntensity",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "[Sensory] preset (default Standard) and volume/intensity sliders (default 0.85f, range 0 to 1)."
	},
	{
		"title": "CustomSensoryAudio, CustomSensoryVisuals, CustomSensoryTinnitus, CustomSensoryMotionEffects, CustomSensoryRadiationFlashes",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Per-channel toggles under [Sensory.Custom] active when ActiveSensoryPreset == SensoryPreset.Custom."
	},
	{
		"title": "EffectiveSensoryAudio, EffectiveSensoryVisuals, EffectiveSensoryTinnitus, EffectiveSensoryMotionEffects, EffectiveSensoryRadiationFlashes, EffectiveSensoryAudioVolume, EffectiveSensoryVisualIntensity",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Resolved flags and clamped scalars combining preset and custom overrides."
	},
	{
		"title": "Bind(ConfigFile config) / Reset()",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Binds entries to the mod's ConfigFile, or clears references on shutdown."
	},
	{
		"title": "GetPresetFlags(SensoryPreset preset, out bool audio, out bool visuals, out bool tinnitus, out bool motion, out bool flashes)",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Returns the boolean channel flags for a named SensoryPreset."
	},
	{
		"title": "SyncCustomFromPreset(SensoryPreset preset)",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Copies a non-custom preset's flags into [Sensory.Custom] so switching to Custom starts from matching values."
	},
	{
		"title": "SensoryFeedbackController",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "[DefaultExecutionOrder(250)] persistent host via ModKit.SingletonHost driving SensoryStateTracker, SensoryAudioController, and lazy SensoryVisualOverlay."
	},
	{
		"title": "CurrentSnapshot",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Latest smoothed physiological/Droid snapshot, or default when idle."
	},
	{
		"title": "EnsureInitialised()",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Spawns the persistent host on non-headless builds."
	},
	{
		"title": "NotifySuitVoiceAlertPlaying()",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Plays a 0.85 s comms crackle if a suit voice alert fires during a solar storm, elevated radiation, or critically low battery."
	},
	{
		"title": "NotifyCommsTransmission(bool isLocal)",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Plays the VHF two-tone beep for remote chat or the Quindar PTT release pip for outgoing local chat."
	},
	{
		"title": "NotifySuitColdBoot(bool isRobot)",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Plays the cold-boot POST spin-up and beep when a worn suit or Droid powers up from empty."
	},
	{
		"title": "PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume)",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Plays a remote player's external cue in 3D space unless headless or yielded."
	},
	{
		"title": "ClearSessionState() / Shutdown()",
		"page": "Host, Config & Visuals · SensoryFeedbackController",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "Resets tracked state, relay timestamps, loops, and overlays on world unload; Shutdown() disposes clips, textures, SensoryAudioBundle, and the host."
	},
	{
		"title": "SensoryVisualOverlay & SensoryCameraEffects",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-visual-overlay",
		"summary": "5-channel scene-space visual renderer combining ScreenSpaceOverlay canvas artefacts (SensoryOverlayTextures) with SensoryCameraEffects (CameraVignette, CameraColorControl, RestoreOverrides, ClearBaselines)."
	},
	{
		"title": "EcgWaveformGraphic & WaveformMode",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#ecg-waveform-graphic",
		"summary": "Resolution-independent vector MaskableGraphic oscilloscope rendering Human, Zrilian, or Robot sweeping ECG traces with phosphor fade."
	},
	{
		"title": "Tick(float dt, float bpm, bool flatline, WaveformMode mode, float amplitudeScale = 1f, float noiseLevel = 0f, bool calibrationPulse = false)",
		"page": "Host, Config & Visuals · EcgWaveformGraphic",
		"href": "./host-config.html#ecg-waveform-graphic",
		"summary": "Advances the sweep at the given BPM and mode, with optional brownout sag, bus jitter, or 1 mV POST calibration square-wave pulse."
	},
	{
		"title": "ClearTrace()",
		"page": "Host, Config & Visuals · EcgWaveformGraphic",
		"href": "./host-config.html#ecg-waveform-graphic",
		"summary": "Clears the ring buffer and resets the sweep cursor."
	},
	{
		"title": "Modules",
		"page": "Overview",
		"href": "./index.html#modules",
		"summary": "Core, Visuals, UI, Configuration, Audio, Simulation, Networking, and Patches modules in Stationeers.SensoryKit."
	},
	{
		"title": "Installation",
		"page": "Overview",
		"href": "./index.html#installation",
		"summary": "Requires sibling imports for StationeersModKit.props and StationeersPrefabKit.props, plus a LaunchPadBooster reference."
	},
	{
		"title": "Quick start",
		"page": "Overview",
		"href": "./index.html#quick-start",
		"summary": "Call SensoryHost.Initialise once in Awake() after clearing ModLifecycle."
	},
	{
		"title": "Embedded audio assets",
		"page": "Overview",
		"href": "./index.html#audio-bundle",
		"summary": "Optional embedded .wav clips (PCM or IMA-ADPCM) under Assets/Build/Audio/ loaded via SensoryAudioBundle and PrefabKit.EmbeddedAssetPack."
	},
	{
		"title": "Design invariants",
		"page": "Overview",
		"href": "./index.html#invariants",
		"summary": "Load-order-independent yielding, headless safety, camera baseline restoration, and per-mod network isolation."
	}
];
