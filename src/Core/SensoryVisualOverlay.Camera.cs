// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Camera post-processing and first-person sway/vignette overrides for
/// <see cref="SensoryVisualOverlay"/>.
/// </summary>
internal sealed partial class SensoryVisualOverlay {
	/// <summary>
	/// Resolves all active conditions into non-competing scene-space post-processing channels
	/// (<c>CameraVignette</c> intensity/blur/chromaticAberration and <c>CameraColorControl</c>
	/// Saturation/Brightness/Contrast) plus optional standing first-person camera motion.
	/// </summary>
	public void ApplyCameraLateUpdate(in SensorySnapshot snap) {
		if (GameManager.IsBatchMode) return;

		float intensity = SensoryConfig.EffectiveSensoryVisualIntensity;
		if (!snap.Valid || intensity <= 0.001f || WorldManager.IsGamePaused || snap.IsDead || CameraController.CinematicMode) {
			RestoreCameraOverrides();
			return;
		}

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		float stunPoints = snap.StunRatio * 100f;
		float vanillaStunVig = Mathf.Lerp(0f, 0.5f, stunPoints / 80f);
		float vanillaStunBlur = Mathf.Lerp(0f, 1f, stunPoints / 50f);
		float vanillaStunSat = Mathf.Lerp(1f, 0f, stunPoints / 100f);
		float vanillaStunBright = Mathf.Lerp(0.98f, 0f, stunPoints / 100f);

		// Perfusion factor: stun, severe hypoxia, and blood-loss shock naturally attenuate heat photophobia
		float perfusion = (1f - snap.StunRatio) * (1f - snap.Hypoxia * 0.72f) * (1f - snap.Trauma * 0.50f);

		// --- Channels 2 & 3: Cone Saturation + Exposure / Photophobia Contrast ---
		if (cam.CameraColorControl != null) {
			if (!_hasCapturedColorBaseline) {
				_vanillaContrast = cam.CameraColorControl.Contrast;
				_hasCapturedColorBaseline = true;
			}

			float desat;
			if (!snap.IsRobot) {
				float hypoxiaDesat = snap.Hypoxia * (snap.IsZrilian ? 0.82f : 0.72f);
				float traumaDesat = snap.Trauma * 0.55f;
				float coldDesat = snap.Hypothermia * (snap.IsZrilian ? 0.54f : 0.42f);
				float hungerDesat = snap.Hunger * (0.24f + snap.Exertion01 * 0.10f);
				float thirstDesat = snap.Thirst * 0.24f;
				desat = SoftUnion(hypoxiaDesat, SoftUnion(traumaDesat, SoftUnion(coldDesat, Mathf.Max(hungerDesat, thirstDesat))));
			} else {
				desat = SoftUnion(
					SoftUnion(snap.DroidPowerStrain * 0.44f, snap.DroidHullDamage * 0.22f),
					Mathf.Max(snap.DroidHeatStrain * 0.24f, snap.DroidSubmersion * 0.30f)
				);
			}

			cam.CameraColorControl.Saturation = Mathf.Clamp01(vanillaStunSat * (1f - desat * intensity));

			if (!snap.IsRobot) {
				// Never stack extra brightness/contrast onto vanilla's LavaVisionFX (CameraFilterPack_NightVisionFX),
				// and never push Brightness past 0.98f where Stationeers' HDR bloom clips to solid white.
				float heatGlare = !CameraController.AlreadyLavaCam && snap.Hyperthermia > 0.12f
					? snap.Hyperthermia * (0.82f + snap.BeatPulse01 * 0.18f) * perfusion
					: 0f;
				float hypoxiaDim = snap.Hypoxia * (snap.IsZrilian ? 0.14f : 0.08f);
				float torporDim = snap.IsZrilian ? snap.Hypothermia * 0.12f : 0f;
				float metabolicDim = SoftUnion(
					SoftUnion(hypoxiaDim, torporDim),
					SoftUnion(snap.Trauma * 0.06f, snap.Hunger * (0.03f + snap.Exertion01 * 0.05f))
				);
				float coldFlatten = snap.Hypothermia * (snap.IsZrilian ? 0.16f : 0.09f);
				float fatigueFlatten = Mathf.Max(snap.Hunger, snap.Thirst) * 0.05f;

				float brightDelta = -metabolicDim * intensity;
				float targetBright = Mathf.Clamp(vanillaStunBright + brightDelta * (1f - snap.StunRatio), 0f, 0.98f);
				cam.CameraColorControl.Brightness = targetBright;

				float contrastDelta = (heatGlare * 0.08f - coldFlatten - fatigueFlatten) * intensity;
				cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast + contrastDelta, 0.5f, 1.12f);
			} else {
				// Cryogenic cold spikes cell internal resistance under actuator load; damaged cells introduce ripple
				float cryoLoadSag = snap.DroidCryoStrain * (0.04f + snap.Exertion01 * 0.08f);
				float cellRipple = snap.DroidCellDamage > 0.05f
					? Mathf.PerlinNoise(Time.unscaledTime * 24f, 6.7f) * 0.07f * snap.DroidCellDamage
					: 0f;
				float sagDim = (snap.DroidPowerStrain * (snap.DroidOnCapacitor ? 0.18f : 0.11f) + cryoLoadSag + cellRipple) * intensity;
				cam.CameraColorControl.Brightness = Mathf.Max(0f, vanillaStunBright - sagDim * (1f - snap.StunRatio));

				// CMOS thermal dark-current ("amp glow") lifts black levels and compresses dynamic range in high heat
				float darkCurrentFlatten = snap.DroidHeatStrain * 0.18f * intensity;
				cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast - darkCurrentFlatten, 0.5f, 2.2f);
			}

			_cameraOverridesApplied = true;
		}

		// --- Channels 1 & 4: Retinal Perfusion Tunnel + Corneal Focus & Chromatic Dispersion ---
		if (TryGetCameraVignetteFields(cam, out object vignette)) {
			if (!_hasCapturedVignetteBaseline && _vignetteChromaField != null) {
				_vanillaChromaticAberration = (float)_vignetteChromaField.GetValue(vignette);
				_hasCapturedVignetteBaseline = true;
			}

			// Channel 1: Multiplicative scene-space peripheral tunnel (never paints muddy fog over snow/sky)
			float tunnelDrive;
			if (!snap.IsRobot) {
				float traumaTunnel = snap.Trauma * (0.62f + snap.BeatPulse01 * 0.26f);
				float hypoxiaTunnel = snap.Hypoxia * 0.78f;
				float heatTunnel = Mathf.InverseLerp(0.32f, 1.0f, snap.Hyperthermia) * (0.48f + snap.BeatPulse01 * 0.22f);
				float torporTunnel = snap.IsZrilian ? snap.Hypothermia * 0.52f : 0f;
				float hungerTunnel = snap.Hunger * (0.28f + snap.Exertion01 * 0.22f);
				float thirstTunnel = snap.Thirst * 0.26f;
				tunnelDrive = SoftUnion(
					SoftUnion(hypoxiaTunnel, Mathf.Max(heatTunnel, torporTunnel)),
					SoftUnion(traumaTunnel, Mathf.Max(hungerTunnel, thirstTunnel))
				);
			} else {
				float powerVig = snap.DroidPowerStrain * (snap.DroidOnCapacitor ? 0.80f : 0.65f);
				tunnelDrive = SoftUnion(powerVig, Mathf.Max(snap.DroidHullDamage * 0.38f, snap.DroidCryoStrain * 0.30f));
			}

			float targetVig = Mathf.Max(vanillaStunVig, tunnelDrive * 0.46f * intensity);
			_vignetteIntensityField?.SetValue(vignette, targetVig);

			// Channel 4a: Peripheral focus blur (heat throb, toxins, Zrilian cold torpor / Human watery eyes, dry-eye blink, concussion)
			float blurDrive = 0f;
			float chromaDrive = 0f;
			if (!snap.IsRobot) {
				float slowWave = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 1.9f);
				float heatBlur = Mathf.InverseLerp(0.18f, 1.0f, snap.Hyperthermia) * (0.42f + snap.BeatPulse01 * 0.14f);
				float heatChroma = Mathf.InverseLerp(0.42f, 1.0f, snap.Hyperthermia) * 1.0f;
				float toxBlur = Mathf.InverseLerp(0.15f, 1.0f, snap.Toxins) * 0.42f * slowWave;
				float tearSwell = Mathf.Sin(_coldTearWavePhase * Mathf.PI);
				float coldBlur;
				float coldTearChroma = 0f;
				if (snap.IsZrilian) {
					coldBlur = Mathf.InverseLerp(0.25f, 1.0f, snap.Hypothermia) * 0.28f;
				} else if (!snap.HasClosedHelmet) {
					float baseWatery = Mathf.InverseLerp(0.18f, 1.0f, snap.Hypothermia) * 0.36f;
					coldBlur = Mathf.Clamp01(baseWatery + tearSwell * snap.Hypothermia * 0.32f);
					coldTearChroma = (baseWatery * 0.9f + tearSwell * snap.Hypothermia * 1.1f);
				} else {
					// Sealed freezing suit: subtle ocular focus sluggishness at severe hypothermia
					coldBlur = Mathf.InverseLerp(0.40f, 1.0f, snap.Hypothermia) * 0.24f;
				}
				float dryEyeBlur = Mathf.Sin(_dryEyeWavePhase * Mathf.PI) * snap.Thirst * 0.24f;
				float concussionBlur = _concussionPulse * 0.38f;

				blurDrive = Mathf.Max(
					Mathf.Max(heatBlur, toxBlur),
					Mathf.Max(coldBlur, Mathf.Max(dryEyeBlur, concussionBlur))
				) * intensity;

				// Channel 4b: Optical chromatic dispersion (toxins diplopia, watery-eye prism, heat haze, acute concussive hit punch)
				float toxChroma = Mathf.InverseLerp(0.12f, 1.0f, snap.Toxins) * 2.6f * slowWave;
				float concussionChroma = _concussionPulse * 3.4f;
				chromaDrive = Mathf.Max(Mathf.Max(toxChroma, Mathf.Max(coldTearChroma, heatChroma)), concussionChroma) * intensity;
			} else {
				blurDrive = Mathf.Max(
					Mathf.Max(snap.DroidSubmersion * 0.32f, snap.DroidCryoStrain * 0.24f),
					Mathf.Max(snap.DroidHeatStrain * 0.18f, _droidFaultPulse * 0.22f)
				) * intensity;
				chromaDrive = Mathf.Max(
					Mathf.Max(_droidFaultPulse * 3.2f, snap.StunRatio * 2.4f),
					snap.DroidSubmersion * 0.9f
				) * intensity;
			}

			_vignetteBlurField?.SetValue(vignette, Mathf.Max(vanillaStunBlur, blurDrive));
			if (_vignetteChromaField != null) {
				_vignetteChromaField.SetValue(vignette, _vanillaChromaticAberration + chromaDrive);
			}

			_cameraOverridesApplied = true;
		}

		// --- Standing First-Person Camera Motion (impact flinch, cold shiver, heat-dizzy sway, toxin drift, Droid OIS jitter) ---
		if (SensoryConfig.EffectiveSensoryMotionEffects && CanApplyCameraMotion() && cam.MainCameraTransform != null) {
			float pitch = _flinchPitch;
			float roll = _flinchRoll;
			if (!snap.IsRobot) {
				if (_shiverBurstTimer > 0f) {
					float amp = Mathf.Lerp(0.05f, 0.18f, snap.Hypothermia) * intensity;
					float t = Time.unscaledTime * 44f;
					pitch += Mathf.Sin(t) * amp;
					roll += Mathf.Cos(t * 1.37f) * amp * 1.2f;
				}
				float dizzy = Mathf.Max(
					Mathf.InverseLerp(0.42f, 1.0f, snap.Hyperthermia),
					Mathf.InverseLerp(0.35f, 1.0f, snap.Toxins) * 0.85f
				);
				if (dizzy > 0.01f) {
					float swayAmp = dizzy * 0.45f * intensity;
					float t = Time.unscaledTime * 2.1f;
					pitch += Mathf.Sin(t * 0.78f) * swayAmp * 0.65f;
					roll += Mathf.Sin(t) * swayAmp;
				}
			} else if (_droidFaultPulse > 0.05f) {
				float oisAmp = _droidFaultPulse * 0.12f * intensity;
				float t = Time.unscaledTime * 68f;
				pitch += Mathf.Sin(t) * oisAmp;
				roll += Mathf.Cos(t * 1.43f) * oisAmp;
			}

			if (Mathf.Abs(pitch) > 0.002f || Mathf.Abs(roll) > 0.002f) {
				cam.MainCameraTransform.localRotation *= Quaternion.Euler(-pitch, 0f, roll);
			}
		}
	}

	/// <summary>
	/// Combines two normalised [0..1] contributions smoothly via <c>1 - (1 - a)(1 - b)</c>.
	/// </summary>
	private static float SoftUnion(float a, float b) => 1f - (1f - Mathf.Clamp01(a)) * (1f - Mathf.Clamp01(b));

	/// <summary>
	/// Returns <c>true</c> only when the local camera is in standing first-person mode where
	/// <see cref="CameraController"/> overwrites <see cref="CameraController.MainCameraTransform"/>
	/// rotation every frame.
	/// </summary>
	private static bool CanApplyCameraMotion() {
		return !CameraController.IsThirdPerson
			&& !CameraController.CinematicMode
			&& !Cursor.visible
			&& InventoryManager.Parent?.ParentSlot == null;
	}

	/// <summary>
	/// Restores <see cref="CameraController.CameraColorControl"/> and <c>CameraVignette</c> fields
	/// to vanilla's stun/baseline targets when sensory visuals are disabled mid-game, paused, or torn down.
	/// </summary>
	private void RestoreCameraOverrides() {
		if (!_cameraOverridesApplied) return;
		_cameraOverridesApplied = false;

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		Human human = InventoryManager.ParentHuman;
		float stun = 0f;
		if (human?.DamageState != null) {
			stun = human.IsDead ? human.DamageState.MaxDamage : human.DamageState.Stun;
		}

		if (cam.CameraColorControl != null) {
			cam.CameraColorControl.Saturation = Mathf.Lerp(1f, 0f, stun / 100f);
			cam.CameraColorControl.Brightness = human != null ? Mathf.Lerp(0.98f, 0f, stun / 100f) : 0.95f;
			if (_hasCapturedColorBaseline) {
				cam.CameraColorControl.Contrast = _vanillaContrast;
			}
		}

		if (TryGetCameraVignetteFields(cam, out object vignette)) {
			_vignetteIntensityField?.SetValue(vignette, Mathf.Lerp(0f, 0.5f, stun / 80f));
			_vignetteBlurField?.SetValue(vignette, Mathf.Lerp(0f, 1f, stun / 50f));
			if (_hasCapturedVignetteBaseline && _vignetteChromaField != null) {
				_vignetteChromaField.SetValue(vignette, _vanillaChromaticAberration);
			}
		}
	}

	/// <summary>
	/// Resolves <c>intensity</c>, <c>blur</c>, and <c>chromaticAberration</c> fields on
	/// <see cref="CameraController"/>'s vignette component via cached reflection.
	/// </summary>
	private static bool TryGetCameraVignetteFields(CameraController cam, out object vignette) {
		vignette = CameraVignetteField?.GetValue(cam);
		if (vignette is not Object unityVignette || unityVignette == null) {
			vignette = null;
			return false;
		}

		if (!_vignetteFieldsResolved) {
			_vignetteFieldsResolved = true;
			System.Type t = vignette.GetType();
			_vignetteIntensityField = AccessTools.Field(t, "intensity");
			_vignetteBlurField = AccessTools.Field(t, "blur");
			_vignetteChromaField = AccessTools.Field(t, "chromaticAberration");
		}
		return true;
	}
}
