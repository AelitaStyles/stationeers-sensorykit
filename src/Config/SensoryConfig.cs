// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using BepInEx.Configuration;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Built-in presets for progressive sensory health and damage feedback.
/// </summary>
public enum SensoryPreset {
	/// <summary>Disable all progressive sensory audio and visual health cues.</summary>
	Off,

	/// <summary>Full progressive symptoms at gentler audio and visual intensity.</summary>
	Accessible,

	/// <summary>Balanced progressive audio and realistic visual symptoms (tinnitus off by default).</summary>
	Standard,

	/// <summary>All progressive audio and visual cues at full fidelity, including tinnitus, tremor, flinch, and radiation flashes.</summary>
	FullImmersion,

	/// <summary>Progressive biological and Droid audio cues only; no visual overlays.</summary>
	AudioOnly,

	/// <summary>Realistic visual symptom overlays only; no added sensory audio.</summary>
	VisualOnly,

	/// <summary>Use individual toggles and sliders under the [Sensory.Custom] config section.</summary>
	Custom
}

/// <summary>
/// The shared <c>[Sensory]</c> and <c>[Sensory.Custom]</c> BepInEx configuration section.
/// Each consuming mod binds it into its own config file via <see cref="Bind"/>.
/// </summary>
public static class SensoryConfig {
	private const float DefaultLevel = 0.85f;

	/// <summary>Active sensory preset.</summary>
	public static ConfigEntry<SensoryPreset> ActiveSensoryPreset { get; private set; }

	/// <summary>Volume for sensory health audio.</summary>
	public static ConfigEntry<float> SensoryAudioVolume { get; private set; }

	/// <summary>Intensity for sensory visual overlays.</summary>
	public static ConfigEntry<float> SensoryVisualIntensity { get; private set; }

	/// <summary>Custom preset: enable progressive sensory audio cues.</summary>
	public static ConfigEntry<bool> CustomSensoryAudio { get; private set; }

	/// <summary>Custom preset: enable realistic visual health and damage overlays.</summary>
	public static ConfigEntry<bool> CustomSensoryVisuals { get; private set; }

	/// <summary>Custom preset: enable high-frequency tinnitus on severe stun spikes.</summary>
	public static ConfigEntry<bool> CustomSensoryTinnitus { get; private set; }

	/// <summary>Custom preset: enable camera impact flinch and cold tremor.</summary>
	public static ConfigEntry<bool> CustomSensoryMotionEffects { get; private set; }

	/// <summary>Custom preset: enable radiation sparkles and phosphene flashes.</summary>
	public static ConfigEntry<bool> CustomSensoryRadiationFlashes { get; private set; }

	private static SensoryPreset Preset => ActiveSensoryPreset?.Value ?? SensoryPreset.Standard;

	/// <summary>Whether progressive sensory audio cues are active.</summary>
	public static bool EffectiveSensoryAudio {
		get {
			if (Preset == SensoryPreset.Custom) return CustomSensoryAudio?.Value ?? true;
			GetPresetFlags(Preset, out bool audio, out _, out _, out _, out _);
			return audio;
		}
	}

	/// <summary>Whether realistic sensory visual overlays are active.</summary>
	public static bool EffectiveSensoryVisuals {
		get {
			if (Preset == SensoryPreset.Custom) return CustomSensoryVisuals?.Value ?? true;
			GetPresetFlags(Preset, out _, out bool visuals, out _, out _, out _);
			return visuals;
		}
	}

	/// <summary>Whether concussion tinnitus is active (opt-in: FullImmersion or Custom only).</summary>
	public static bool EffectiveSensoryTinnitus {
		get {
			if (!EffectiveSensoryAudio) return false;
			if (Preset == SensoryPreset.Custom) return CustomSensoryTinnitus?.Value ?? false;
			GetPresetFlags(Preset, out _, out _, out bool tinnitus, out _, out _);
			return tinnitus;
		}
	}

	/// <summary>Whether camera impact flinch and cold tremor are active.</summary>
	public static bool EffectiveSensoryMotionEffects {
		get {
			if (!EffectiveSensoryVisuals) return false;
			if (Preset == SensoryPreset.Custom) return CustomSensoryMotionEffects?.Value ?? true;
			GetPresetFlags(Preset, out _, out _, out _, out bool motion, out _);
			return motion;
		}
	}

	/// <summary>Whether radiation sparkles and phosphene flashes are active.</summary>
	public static bool EffectiveSensoryRadiationFlashes {
		get {
			if (!EffectiveSensoryVisuals) return false;
			if (Preset == SensoryPreset.Custom) return CustomSensoryRadiationFlashes?.Value ?? true;
			GetPresetFlags(Preset, out _, out _, out _, out _, out bool flashes);
			return flashes;
		}
	}

	/// <summary>Sensory audio volume multiplier after the preset is applied (0 to 1).</summary>
	public static float EffectiveSensoryAudioVolume {
		get {
			if (!EffectiveSensoryAudio) return 0f;
			float userVolume = SensoryAudioVolume != null ? Mathf.Clamp01(SensoryAudioVolume.Value) : DefaultLevel;
			return Preset == SensoryPreset.Accessible ? userVolume * 0.85f : userVolume;
		}
	}

	/// <summary>Sensory visual intensity multiplier after the preset is applied (0 to 1).</summary>
	public static float EffectiveSensoryVisualIntensity {
		get {
			if (!EffectiveSensoryVisuals) return 0f;
			float userIntensity = SensoryVisualIntensity != null ? Mathf.Clamp01(SensoryVisualIntensity.Value) : DefaultLevel;
			return Preset switch {
				SensoryPreset.Accessible => userIntensity * 0.65f,
				SensoryPreset.FullImmersion => Mathf.Clamp01(userIntensity * 1.15f),
				_ => userIntensity
			};
		}
	}

	/// <summary>
	/// Resolves the feature flags of a named <see cref="SensoryPreset"/>.
	/// </summary>
	public static void GetPresetFlags(
		SensoryPreset preset,
		out bool audio,
		out bool visuals,
		out bool tinnitus,
		out bool motion,
		out bool flashes
	) {
		audio = preset is not (SensoryPreset.Off or SensoryPreset.VisualOnly);
		visuals = preset is not (SensoryPreset.Off or SensoryPreset.AudioOnly);
		tinnitus = preset == SensoryPreset.FullImmersion;
		motion = preset is SensoryPreset.Standard or SensoryPreset.FullImmersion or SensoryPreset.VisualOnly;
		flashes = preset is SensoryPreset.Standard or SensoryPreset.FullImmersion or SensoryPreset.VisualOnly;
	}

	/// <summary>
	/// Copies a preset's flags into the <c>[Sensory.Custom]</c> entries, so switching to
	/// <see cref="SensoryPreset.Custom"/> later starts from the same values.
	/// </summary>
	public static void SyncCustomFromPreset(SensoryPreset preset) {
		if (preset == SensoryPreset.Custom) return;
		GetPresetFlags(preset, out bool audio, out bool visuals, out bool tinnitus, out bool motion, out bool flashes);
		if (CustomSensoryAudio != null) CustomSensoryAudio.Value = audio;
		if (CustomSensoryVisuals != null) CustomSensoryVisuals.Value = visuals;
		if (CustomSensoryTinnitus != null) CustomSensoryTinnitus.Value = tinnitus;
		if (CustomSensoryMotionEffects != null) CustomSensoryMotionEffects.Value = motion;
		if (CustomSensoryRadiationFlashes != null) CustomSensoryRadiationFlashes.Value = flashes;
	}

	/// <summary>
	/// Binds all sensory entries into <paramref name="config"/>.
	/// </summary>
	public static void Bind(ConfigFile config) {
		ActiveSensoryPreset = config.Bind(
			"Sensory",
			"SensoryPreset",
			SensoryPreset.Standard,
			"Health and damage feedback preset: Off, Accessible, Standard, FullImmersion, AudioOnly, VisualOnly, or Custom."
		);

		SensoryAudioVolume = config.Bind(
			"Sensory",
			"AudioVolume",
			DefaultLevel,
			new ConfigDescription("Volume for sensory health audio.", new AcceptableValueRange<float>(0.0f, 1.0f))
		);

		SensoryVisualIntensity = config.Bind(
			"Sensory",
			"VisualIntensity",
			DefaultLevel,
			new ConfigDescription("Intensity for sensory visual overlays.", new AcceptableValueRange<float>(0.0f, 1.0f))
		);

		CustomSensoryAudio = config.Bind("Sensory.Custom", "EnableAudio", true, "Enable sensory health audio (Custom preset).");
		CustomSensoryVisuals = config.Bind("Sensory.Custom", "EnableVisuals", true, "Enable sensory visual overlays (Custom preset).");
		CustomSensoryTinnitus = config.Bind("Sensory.Custom", "EnableTinnitus", false, "Enable ear ringing on heavy stun (Custom preset).");
		CustomSensoryMotionEffects = config.Bind("Sensory.Custom", "EnableMotionEffects", true, "Enable camera impact flinch, cold tremor, heat sway, and Droid gimbal recoil (Custom preset).");
		CustomSensoryRadiationFlashes = config.Bind("Sensory.Custom", "EnableRadiationFlashes", true, "Enable radiation pixel flashes, Droid H-sync glitch lines, and brownout flicker (Custom preset).");
	}

	/// <summary>
	/// Drops all entry references on plugin teardown.
	/// </summary>
	public static void Reset() {
		ActiveSensoryPreset = null;
		SensoryAudioVolume = null;
		SensoryVisualIntensity = null;
		CustomSensoryAudio = null;
		CustomSensoryVisuals = null;
		CustomSensoryTinnitus = null;
		CustomSensoryMotionEffects = null;
		CustomSensoryRadiationFlashes = null;
	}
}
