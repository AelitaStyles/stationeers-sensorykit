/* Auto-generated static search index for local file:// and GitHub Pages docs. */
window.DOCS_INDEX = [
	{
		"title": "SensoryAudioMixers",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Resolves and caches Stationeers' SFX (falling back to Master or StatusUpdates.Instance.Audio ), External , and Occluded…"
	},
	{
		"title": "Sfx / External / Occluded",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Lazily resolves and returns the corresponding Stationeers mixer group."
	},
	{
		"title": "EnsureResolved()",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Populates cached mixer references from AudioManager.MixerGroups , returning true once Sfx is available."
	},
	{
		"title": "Reset()",
		"page": "Audio, Simulation & Networking · SensoryAudioMixers",
		"href": "./audio-simulation.html#sensory-audio-mixers",
		"summary": "Clears cached mixer references on world unload or plugin shutdown."
	},
	{
		"title": "SensoryAudioBundle",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-bundle",
		"summary": "Delegates embedded AssetBundle loading to Stationeers.PrefabKit.EmbeddedBundleHandle with sentinel clip \"heartbeat_s1\"…"
	},
	{
		"title": "SensoryAudioController & SensoryProceduralAudio",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#sensory-audio-controller",
		"summary": "Four-channel audio arbiter (Single Vocal Tract, Visceral BPM Heartbeat/Tinnitus, Physical Surface Contact, and…"
	},
	{
		"title": "Simulation & State",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#simulation",
		"summary": ""
	},
	{
		"title": "CardiacBpmModel & OrganicBpmInputs",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Pure-maths heart-rate model driven by hypoxia, hypercapnia, trauma, exertion, and thermal stress via an OrganicBpmInputs struct."
	},
	{
		"title": "SensoryCurves",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Pure 3-stage progressive symptom severity curves with asymmetric rise/recovery hysteresis."
	},
	{
		"title": "SensoryStateTracker & SensorySnapshot",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Per-frame physiological, Droid, and worn-gear damage tracker producing an immutable snapshot for audio and visuals."
	},
	{
		"title": "PlayerStateHelper",
		"page": "Audio, Simulation & Networking · Simulation & State",
		"href": "./audio-simulation.html#simulation",
		"summary": "Shared queries for helmet seal, suit state, optics, storm intensity, and organic vs Droid species."
	},
	{
		"title": "Multiplayer Networking (SensoryCueKind, SensoryAudioMessage, SensoryAudioCodec, SensoryNetwork)",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#networking",
		"summary": "Broadcasts external cues audible to nearby players ( DryCough , ColdShiver , BruteHit , BurnSizzle , DroidServo ,…"
	},
	{
		"title": "Harmony Patches (SensoryPatches)",
		"page": "Audio, Simulation & Networking",
		"href": "./audio-simulation.html#patches",
		"summary": "Patches Human.UpdateBreathingAudio , Human.UpdateBreathingState , and Human.PlayBreathAudio for metabolic-stress…"
	},
	{
		"title": "SensoryHost",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-host",
		"summary": "Wires configuration binding, LaunchPadBooster message registration, ModLifecycle world-clear/shutdown hooks,…"
	},
	{
		"title": "Initialise(ManualLogSource log, ConfigFile config, ModLifecycle lifecycle, Mod mod, Func<bool> shouldYield = null)",
		"page": "Host, Config & Visuals · SensoryHost",
		"href": "./host-config.html#sensory-host",
		"summary": "Binds SensoryConfig , registers SensoryAudioMessage on mod.Networking , registers OnClearWorld and OnShutdown on…"
	},
	{
		"title": "internal bool IsYielded",
		"page": "Host, Config & Visuals · SensoryHost",
		"href": "./host-config.html#sensory-host",
		"summary": "Thread-safe volatile flag indicating a companion mod owns status-effect audio and visuals so this copy stays idle."
	},
	{
		"title": "SensoryPreset & SensoryConfig",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-config",
		"summary": "Shared [Sensory] and [Sensory.Custom] BepInEx configuration supporting seven presets: Off , Accessible , Standard…"
	},
	{
		"title": "ActiveSensoryPreset , SensoryAudioVolume , SensoryVisualIntensity",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Top-level [Sensory] preset selector and master volume/intensity sliders."
	},
	{
		"title": "CustomSensoryAudio , CustomSensoryVisuals , CustomSensoryTinnitus , CustomSensoryMotionEffects , CustomSensoryRadiationFlashes",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Per-channel overrides under [Sensory.Custom] used when ActiveSensoryPreset == SensoryPreset.Custom ."
	},
	{
		"title": "EffectiveSensoryAudio , EffectiveSensoryVisuals , EffectiveSensoryTinnitus , EffectiveSensoryMotionEffects , EffectiveSensoryRadiationFlashes , EffectiveSensoryAudioVolume , EffectiveSensoryVisualIntensity",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Resolved effective flags and clamped scalars combining the active preset with custom overrides."
	},
	{
		"title": "Bind(ConfigFile config) / Reset()",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Binds entries into the consuming mod's BepInEx config file or clears references on shutdown."
	},
	{
		"title": "GetPresetFlags(...) / SyncCustomFromPreset(...)",
		"page": "Host, Config & Visuals · SensoryPreset & SensoryConfig",
		"href": "./host-config.html#sensory-config",
		"summary": "Maps a SensoryPreset to individual boolean channel flags or copies a preset's defaults into the Custom* entries."
	},
	{
		"title": "SensoryFeedbackController",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-feedback-controller",
		"summary": "[DefaultExecutionOrder(250)] persistent DontDestroyOnLoad coordinator driving SensoryStateTracker ,…"
	},
	{
		"title": "SensoryVisualOverlay",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#sensory-visual-overlay",
		"summary": "5-channel scene-space visual symptom renderer driving Stationeers' CameraVignette (intensity, blur, chromatic…"
	},
	{
		"title": "EcgWaveformGraphic & WaveformMode",
		"page": "Host, Config & Visuals",
		"href": "./host-config.html#ecg-waveform-graphic",
		"summary": "Vector MaskableGraphic oscilloscope rendering Human, Zrilian, or Robot sweeping ECG traces with phosphor fade."
	},
	{
		"title": "Tick(...) / ClearTrace()",
		"page": "Host, Config & Visuals · EcgWaveformGraphic",
		"href": "./host-config.html#ecg-waveform-graphic",
		"summary": "Advances the ECG sweep cursor at the given BPM and WaveformMode or clears the ring buffer."
	},
	{
		"title": "Modules",
		"page": "Overview",
		"href": "./index.html#modules",
		"summary": ""
	},
	{
		"title": "Installation",
		"page": "Overview",
		"href": "./index.html#installation",
		"summary": "StationeersSensoryKit.props requires sibling imports for StationeersModKit.props and StationeersPrefabKit.props , plus…"
	},
	{
		"title": "Quick start",
		"page": "Overview",
		"href": "./index.html#quick-start",
		"summary": "Initialise SensoryHost once from your plugin's Awake() after clearing ModLifecycle . A primary medical mod passes…"
	},
	{
		"title": "Embedded audio bundle",
		"page": "Overview",
		"href": "./index.html#audio-bundle",
		"summary": "Consuming mods may ship an optional embedded Unity AssetBundle at <AssemblyName>.Assets.<assemblyname lower…"
	},
	{
		"title": "Design invariants",
		"page": "Overview",
		"href": "./index.html#invariants",
		"summary": "Stationeers Sensory Kit · Namespace Stationeers.SensoryKit · MIT Licence"
	}
];
