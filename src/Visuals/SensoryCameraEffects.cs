// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Linq.Expressions;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Stationeers.SensoryKit;

/// <summary>
/// Camera post-processing and first-person sway/vignette overrides owned by
/// <see cref="SensoryVisualOverlay"/>.
/// </summary>
internal sealed class SensoryCameraEffects {
	/// <summary>
	/// Baseline post-processing targets derived from vanilla's stun curve so sensory effects
	/// compose monotonically without fighting stun darkening or blur.
	/// </summary>
	private struct VanillaStunTargets {
		/// <summary>Vanilla vignette intensity for the current stun value.</summary>
		public float Vignette { get; set; }

		/// <summary>Vanilla optical blur for the current stun value.</summary>
		public float Blur { get; set; }

		/// <summary>Vanilla colour saturation for the current stun value.</summary>
		public float Saturation { get; set; }

		/// <summary>Vanilla scene brightness for the current stun value.</summary>
		public float Brightness { get; set; }
	}

	private bool _cameraOverridesApplied;
	private bool _hasCapturedColorBaseline;
	private float _vanillaContrast = 1f;
	private bool _hasCapturedVignetteBaseline;
	private float _vanillaChromaticAberration;

	// Transient physiological & motion timers owned by camera effects
	private float _flinchPitch;
	private float _flinchRoll;
	private float _concussionPulse;
	private float _droidFaultPulse;
	private float _dryEyeTimer = 12f;
	private float _dryEyeWavePhase;
	private float _coldTearTimer = 6f;
	private float _coldTearWavePhase;
	private float _shiverBurstTimer;
	private float _shiverCooldown = 5f;

	/// <summary>
	/// Advances transient concussion, tear-wave, flinch, and shiver timers for the current frame.
	/// </summary>
	public void Tick(in SensorySnapshot snap, float clampedDt, float intensity) {
		UpdateShockPulses(in snap, clampedDt);
		UpdatePeriodicTearWaves(in snap, clampedDt);
		UpdateCameraMotionTimers(in snap, clampedDt, intensity);
	}

	/// <summary>
	/// Zeroes active transient flinch, shock, tear-wave, and shiver burst state.
	/// </summary>
	public void ClearTransientState() {
		_flinchPitch = 0f;
		_flinchRoll = 0f;
		_concussionPulse = 0f;
		_droidFaultPulse = 0f;
		_dryEyeWavePhase = 0f;
		_coldTearWavePhase = 0f;
		_shiverBurstTimer = 0f;
	}

	/// <summary>
	/// Resets transient timers, cooldowns, and captured post-process baselines on world teardown.
	/// </summary>
	public void ClearSessionState() {
		ClearTransientState();
		_dryEyeTimer = 12f;
		_coldTearTimer = 6f;
		_shiverCooldown = 5f;
		_hasCapturedColorBaseline = false;
		_hasCapturedVignetteBaseline = false;
	}

	/// <summary>
	/// Returns <c>true</c> when sensory visual overlays and camera post-processing should be suppressed.
	/// </summary>
	public static bool ShouldSuppressVisuals(in SensorySnapshot snap, float intensity) =>
		!snap.Valid
		|| intensity <= 0.001f
		|| WorldManager.IsGamePaused
		|| snap.IsDead
		|| CameraController.CinematicMode;

	/// <summary>
	/// Resolves all active conditions into non-competing scene-space post-processing channels
	/// (<c>CameraVignette</c> intensity/blur/chromaticAberration and <c>CameraColorControl</c>
	/// Saturation/Brightness/Contrast) plus optional standing first-person camera motion.
	/// </summary>
	public void ApplyLateUpdate(in SensorySnapshot snap) {
		if (GameManager.IsBatchMode) return;

		float intensity = SensoryConfig.EffectiveSensoryVisualIntensity;
		if (ShouldSuppressVisuals(in snap, intensity)) {
			RestoreOverrides();
			return;
		}

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		VanillaStunTargets stun = ComputeVanillaStunTargets(snap.StunRatio * 100f);
		if (!snap.SuppressVignette) {
			ApplyColorControl(cam, in snap, in stun, intensity);
			ApplyVignetteAndOptics(cam, in snap, in stun, intensity);
		} else {
			RestoreOverrides();
		}
		if (!snap.SuppressCameraMotion) {
			ApplyFirstPersonMotion(cam, in snap, intensity);
		}
	}

	private void UpdateShockPulses(in SensorySnapshot snap, float clampedDt) {
		if (!snap.IsRobot) {
			float painShock = Mathf.Max(snap.BruteHitIntensity, snap.BurnTickIntensity * 0.48f);
			if (painShock > 0.06f) {
				_concussionPulse = Mathf.Clamp01(Mathf.Max(_concussionPulse, painShock));
			}
			_droidFaultPulse = 0f;
		} else {
			float faultSpike = Mathf.Max(
				Mathf.Max(snap.DroidFaultIntensity, snap.StunSpikeIntensity),
				Mathf.Max(snap.BruteHitIntensity * 0.85f, snap.BurnTickIntensity * 0.75f)
			);
			if (faultSpike > 0.05f) {
				_droidFaultPulse = Mathf.Clamp01(Mathf.Max(_droidFaultPulse, faultSpike));
			}
			_concussionPulse = 0f;
		}
		_concussionPulse = Mathf.MoveTowards(_concussionPulse, 0f, clampedDt * 1.85f);
		_droidFaultPulse = Mathf.MoveTowards(_droidFaultPulse, 0f, clampedDt * 2.60f);
	}

	private void UpdatePeriodicTearWaves(in SensorySnapshot snap, float clampedDt) {
		StepPeriodicWave(
			active: !snap.IsRobot && !snap.IsUnconscious && snap.Thirst > 0.52f,
			severity: snap.Thirst,
			dt: clampedDt,
			waveDuration: 1.6f,
			maxCooldown: 22f,
			minCooldown: 11f,
			idleTimerCap: 10f,
			ref _dryEyeWavePhase,
			ref _dryEyeTimer
		);

		StepPeriodicWave(
			active: !snap.IsRobot && !snap.IsZrilian && !snap.IsUnconscious && !snap.HasClosedHelmet && snap.Hypothermia > 0.22f,
			severity: snap.Hypothermia,
			dt: clampedDt,
			waveDuration: 2.4f,
			maxCooldown: 11f,
			minCooldown: 4.5f,
			idleTimerCap: 5f,
			ref _coldTearWavePhase,
			ref _coldTearTimer
		);
	}

	private static void StepPeriodicWave(
		bool active,
		float severity,
		float dt,
		float waveDuration,
		float maxCooldown,
		float minCooldown,
		float idleTimerCap,
		ref float wavePhase,
		ref float timer
	) {
		if (!active) {
			wavePhase = Mathf.MoveTowards(wavePhase, 0f, dt * 2f);
			timer = Mathf.Min(timer, idleTimerCap);
			return;
		}
		if (wavePhase > 0f) {
			wavePhase = Mathf.MoveTowards(wavePhase, 0f, dt / waveDuration);
			return;
		}
		timer -= dt;
		if (timer <= 0f) {
			wavePhase = 1f;
			timer = Mathf.Lerp(maxCooldown, minCooldown, severity) * Random.Range(0.8f, 1.2f);
		}
	}

	private void UpdateCameraMotionTimers(in SensorySnapshot snap, float clampedDt, float intensity) {
		if (!SensoryConfig.EffectiveSensoryMotionEffects || snap.IsUnconscious || !CanApplyCameraMotion()) {
			_flinchPitch = 0f;
			_flinchRoll = 0f;
			_shiverBurstTimer = 0f;
			return;
		}
		UpdateFlinchOffsets(in snap, clampedDt, intensity);
		UpdateShiverBurst(in snap, clampedDt);
	}

	private void UpdateFlinchOffsets(in SensorySnapshot snap, float clampedDt, float intensity) {
		float hit = Mathf.Max(snap.BruteHitIntensity, snap.BurnTickIntensity * 0.65f);
		if (hit > 0.05f) {
			float joltScale = snap.IsRobot ? 0.72f : 1.0f;
			float rollSign = Random.value < 0.5f ? -1f : 1f;
			_flinchPitch += Random.Range(0.6f, 1.35f) * hit * joltScale * intensity;
			_flinchRoll += rollSign * Random.Range(0.5f, 1.25f) * hit * joltScale * intensity;
		}
		float damp = Mathf.Exp(-clampedDt * (snap.IsRobot ? 22.0f : 9.0f));
		_flinchPitch *= damp;
		_flinchRoll *= damp;
	}

	private void UpdateShiverBurst(in SensorySnapshot snap, float clampedDt) {
		if (snap.IsRobot || snap.IsZrilian || snap.Hypothermia <= 0.32f) {
			_shiverBurstTimer = 0f;
			return;
		}
		if (_shiverBurstTimer > 0f) {
			_shiverBurstTimer -= clampedDt;
			return;
		}
		_shiverCooldown -= clampedDt;
		if (_shiverCooldown <= 0f) {
			_shiverBurstTimer = Random.Range(0.45f, 0.95f);
			_shiverCooldown = Mathf.Lerp(9.0f, 3.2f, snap.Hypothermia) * Random.Range(0.75f, 1.25f);
		}
	}

	/// <summary>
	/// Computes vanilla's stun post-processing targets for <paramref name="stunPoints"/> (0..100).
	/// </summary>
	private static VanillaStunTargets ComputeVanillaStunTargets(float stunPoints) => new() {
		Vignette = Mathf.Lerp(0f, 0.5f, stunPoints / 80f),
		Blur = Mathf.Lerp(0f, 1f, stunPoints / 50f),
		Saturation = Mathf.Lerp(1f, 0f, stunPoints / 100f),
		Brightness = Mathf.Lerp(0.98f, 0f, stunPoints / 100f)
	};

	/// <summary>
	/// Captures the colour-grading baseline once and applies desaturation, brightness, and contrast overrides.
	/// </summary>
	private void ApplyColorControl(CameraController cam, in SensorySnapshot snap, in VanillaStunTargets stun, float intensity) {
		if (cam.CameraColorControl == null) return;
		if (!_hasCapturedColorBaseline) {
			_vanillaContrast = cam.CameraColorControl.Contrast;
			_hasCapturedColorBaseline = true;
		}

		float desat = ComputeDesaturation(in snap);
		cam.CameraColorControl.Saturation = Mathf.Clamp01(stun.Saturation * (1f - desat * intensity));

		if (!snap.IsRobot) {
			ApplyOrganicExposure(cam, in snap, stun.Brightness, intensity);
		} else {
			ApplyDroidExposure(cam, in snap, stun.Brightness, intensity);
		}
		_cameraOverridesApplied = true;
	}

	/// <summary>
	/// Computes normalised [0..1] cone-starvation or Droid sensor colour washout.
	/// </summary>
	private static float ComputeDesaturation(in SensorySnapshot snap) {
		if (snap.IsRobot) {
			return SoftUnion(
				SoftUnion(snap.DroidPowerStrain * 0.44f, snap.DroidHullDamage * 0.22f),
				Mathf.Max(snap.DroidHeatStrain * 0.24f, snap.DroidSubmersion * 0.30f)
			);
		}
		float hypoxiaDesat = snap.Hypoxia * (snap.IsZrilian ? 0.82f : 0.72f);
		float traumaDesat = snap.Trauma * 0.55f;
		float coldDesat = snap.Hypothermia * (snap.IsZrilian ? 0.54f : 0.42f);
		float hungerDesat = snap.Hunger * (0.24f + snap.Exertion01 * 0.10f);
		float thirstDesat = snap.Thirst * 0.24f;
		return SoftUnion(hypoxiaDesat, SoftUnion(traumaDesat, SoftUnion(coldDesat, Mathf.Max(hungerDesat, thirstDesat))));
	}

	/// <summary>
	/// Applies organic photophobia contrast glare and metabolic dimming without stacking onto vanilla lava vision.
	/// </summary>
	private void ApplyOrganicExposure(CameraController cam, in SensorySnapshot snap, float vanillaStunBright, float intensity) {
		// Perfusion factor: stun, severe hypoxia, and blood-loss shock naturally attenuate heat photophobia.
		float perfusion = (1f - snap.StunRatio) * (1f - snap.Hypoxia * 0.72f) * (1f - snap.Trauma * 0.50f);

		// Never stack extra brightness/contrast onto vanilla's LavaVisionFX, and never push Brightness past 0.98f.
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

		float targetBright = Mathf.Clamp(vanillaStunBright - metabolicDim * intensity * (1f - snap.StunRatio), 0f, 0.98f);
		cam.CameraColorControl.Brightness = targetBright;

		float contrastDelta = (heatGlare * 0.08f - coldFlatten - fatigueFlatten) * intensity;
		cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast + contrastDelta, 0.5f, 1.12f);
	}

	/// <summary>
	/// Applies Droid power/cryo voltage-sag dimming, cell ripple, and thermal dark-current contrast compression.
	/// </summary>
	private void ApplyDroidExposure(CameraController cam, in SensorySnapshot snap, float vanillaStunBright, float intensity) {
		// Cryogenic cold spikes cell internal resistance under actuator load; damaged cells introduce ripple.
		float cryoLoadSag = snap.DroidCryoStrain * (0.04f + snap.Exertion01 * 0.08f);
		float cellRipple = snap.DroidCellDamage > 0.05f
			? Mathf.PerlinNoise(Time.unscaledTime * 24f, 6.7f) * 0.07f * snap.DroidCellDamage
			: 0f;
		float powerWeight = snap.DroidOnCapacitor ? 0.18f : 0.11f;
		float sagDim = (snap.DroidPowerStrain * powerWeight + cryoLoadSag + cellRipple) * intensity;
		cam.CameraColorControl.Brightness = Mathf.Max(0f, vanillaStunBright - sagDim * (1f - snap.StunRatio));

		// CMOS thermal dark-current ("amp glow") lifts black levels and compresses dynamic range in high heat.
		float darkCurrentFlatten = snap.DroidHeatStrain * 0.18f * intensity;
		cam.CameraColorControl.Contrast = Mathf.Clamp(_vanillaContrast - darkCurrentFlatten, 0.5f, 2.2f);
	}

	/// <summary>
	/// Captures the vignette baseline once and writes tunnel intensity, optical blur, and chromatic aberration.
	/// </summary>
	private void ApplyVignetteAndOptics(
		CameraController cam,
		in SensorySnapshot snap,
		in VanillaStunTargets stun,
		float intensity
	) {
		if (!CameraVignetteAccessor.TryGet(cam, out object vignette)) return;

		if (!_hasCapturedVignetteBaseline && CameraVignetteAccessor.TryGetChroma(vignette, out float baseChroma)) {
			_vanillaChromaticAberration = baseChroma;
			_hasCapturedVignetteBaseline = true;
		}

		float tunnelDrive = ComputeTunnelDrive(in snap);
		CameraVignetteAccessor.SetIntensity(vignette, Mathf.Max(stun.Vignette, tunnelDrive * 0.46f * intensity));

		ComputeBlurAndChroma(in snap, intensity, out float blurDrive, out float chromaDrive);
		CameraVignetteAccessor.SetBlur(vignette, Mathf.Max(stun.Blur, blurDrive));
		CameraVignetteAccessor.SetChroma(vignette, _vanillaChromaticAberration + chromaDrive);

		_cameraOverridesApplied = true;
	}

	/// <summary>
	/// Computes normalised [0..1] peripheral tunnel-vision drive across active physiological or Droid strains.
	/// </summary>
	private static float ComputeTunnelDrive(in SensorySnapshot snap) {
		if (snap.IsRobot) {
			float powerVig = snap.DroidPowerStrain * (snap.DroidOnCapacitor ? 0.80f : 0.65f);
			return SoftUnion(powerVig, Mathf.Max(snap.DroidHullDamage * 0.38f, snap.DroidCryoStrain * 0.30f));
		}
		float traumaTunnel = snap.Trauma * (0.62f + snap.BeatPulse01 * 0.26f);
		float hypoxiaTunnel = snap.Hypoxia * 0.78f;
		float heatTunnel = Mathf.InverseLerp(0.32f, 1.0f, snap.Hyperthermia) * (0.48f + snap.BeatPulse01 * 0.22f);
		float torporTunnel = snap.IsZrilian ? snap.Hypothermia * 0.52f : 0f;
		float hungerTunnel = snap.Hunger * (0.28f + snap.Exertion01 * 0.22f);
		float thirstTunnel = snap.Thirst * 0.26f;
		return SoftUnion(
			SoftUnion(hypoxiaTunnel, Mathf.Max(heatTunnel, torporTunnel)),
			SoftUnion(traumaTunnel, Mathf.Max(hungerTunnel, thirstTunnel))
		);
	}

	/// <summary>
	/// Resolves corneal/lens blur and chromatic dispersion drives for organic or robotic vision.
	/// </summary>
	private void ComputeBlurAndChroma(
		in SensorySnapshot snap,
		float intensity,
		out float blurDrive,
		out float chromaDrive
	) {
		if (snap.IsRobot) {
			blurDrive = Mathf.Max(
				Mathf.Max(snap.DroidSubmersion * 0.32f, snap.DroidCryoStrain * 0.24f),
				Mathf.Max(snap.DroidHeatStrain * 0.18f, _droidFaultPulse * 0.22f)
			) * intensity;
			chromaDrive = Mathf.Max(
				Mathf.Max(_droidFaultPulse * 3.2f, snap.StunRatio * 2.4f),
				snap.DroidSubmersion * 0.9f
			) * intensity;
			return;
		}

		float slowWave = 0.82f + 0.18f * Mathf.Sin(Time.unscaledTime * 1.9f);
		float heatBlur = Mathf.InverseLerp(0.18f, 1.0f, snap.Hyperthermia) * (0.42f + snap.BeatPulse01 * 0.14f);
		float heatChroma = Mathf.InverseLerp(0.42f, 1.0f, snap.Hyperthermia) * 1.0f;
		float toxBlur = Mathf.InverseLerp(0.15f, 1.0f, snap.Toxins) * 0.42f * slowWave;
		ComputeOrganicColdBlur(in snap, _coldTearWavePhase, out float coldBlur, out float coldTearChroma);
		float dryEyeBlur = Mathf.Sin(_dryEyeWavePhase * Mathf.PI) * snap.Thirst * 0.24f;
		float concussionBlur = _concussionPulse * 0.38f;

		blurDrive = Mathf.Max(
			Mathf.Max(heatBlur, toxBlur),
			Mathf.Max(coldBlur, Mathf.Max(dryEyeBlur, concussionBlur))
		) * intensity;

		float toxChroma = Mathf.InverseLerp(0.12f, 1.0f, snap.Toxins) * 2.6f * slowWave;
		float concussionChroma = _concussionPulse * 3.4f;
		chromaDrive = Mathf.Max(Mathf.Max(toxChroma, Mathf.Max(coldTearChroma, heatChroma)), concussionChroma) * intensity;
	}

	/// <summary>
	/// Computes cold-induced blur and watery-eye chromatic dispersion for Humans and Zrilians.
	/// </summary>
	private static void ComputeOrganicColdBlur(
		in SensorySnapshot snap,
		float coldTearWavePhase,
		out float coldBlur,
		out float coldTearChroma
	) {
		coldTearChroma = 0f;
		if (snap.IsZrilian) {
			coldBlur = Mathf.InverseLerp(0.25f, 1.0f, snap.Hypothermia) * 0.28f;
			return;
		}
		if (!snap.HasClosedHelmet) {
			float tearSwell = Mathf.Sin(coldTearWavePhase * Mathf.PI);
			float baseWatery = Mathf.InverseLerp(0.18f, 1.0f, snap.Hypothermia) * 0.36f;
			coldBlur = Mathf.Clamp01(baseWatery + tearSwell * snap.Hypothermia * 0.32f);
			coldTearChroma = baseWatery * 0.9f + tearSwell * snap.Hypothermia * 1.1f;
			return;
		}
		// Sealed freezing suit: subtle ocular focus sluggishness at severe hypothermia.
		coldBlur = Mathf.InverseLerp(0.40f, 1.0f, snap.Hypothermia) * 0.24f;
	}

	/// <summary>
	/// Applies standing first-person flinch, shiver, dizziness sway, or Droid OIS recoil to the camera rotation.
	/// </summary>
	private void ApplyFirstPersonMotion(
		CameraController cam,
		in SensorySnapshot snap,
		float intensity
	) {
		if (!SensoryConfig.EffectiveSensoryMotionEffects || !CanApplyCameraMotion() || cam.MainCameraTransform == null) {
			return;
		}

		float pitch = _flinchPitch;
		float roll = _flinchRoll;
		if (!snap.IsRobot) {
			AddOrganicMotionOffsets(in snap, _shiverBurstTimer, intensity, ref pitch, ref roll);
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

	/// <summary>
	/// Accumulates organic cold-shiver tremor and heat/toxin dizziness sway into pitch and roll offsets.
	/// </summary>
	private static void AddOrganicMotionOffsets(
		in SensorySnapshot snap,
		float shiverBurstTimer,
		float intensity,
		ref float pitch,
		ref float roll
	) {
		if (shiverBurstTimer > 0f) {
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
	}

	/// <summary>
	/// Combines two normalised [0..1] contributions smoothly via <c>1 - (1 - a)(1 - b)</c>.
	/// </summary>
	public static float SoftUnion(float a, float b) => 1f - (1f - Mathf.Clamp01(a)) * (1f - Mathf.Clamp01(b));

	/// <summary>
	/// Returns <c>true</c> only when the local camera is in standing first-person mode where
	/// <see cref="CameraController"/> overwrites <see cref="CameraController.MainCameraTransform"/>
	/// rotation every frame.
	/// </summary>
	public static bool CanApplyCameraMotion() =>
		!CameraController.IsThirdPerson
		&& !CameraController.CinematicMode
		&& !Cursor.visible
		&& InventoryManager.Parent.IsAlive()
		&& InventoryManager.Parent.ParentSlot == null;

	/// <summary>
	/// Restores <see cref="CameraController.CameraColorControl"/> and <c>CameraVignette</c> fields
	/// to vanilla's stun/baseline targets when sensory visuals are disabled mid-game, paused, or torn down.
	/// </summary>
	public void RestoreOverrides() {
		if (!_cameraOverridesApplied) return;
		_cameraOverridesApplied = false;

		CameraController cam = CameraController.Instance;
		if (cam == null) return;

		Human human = InventoryManager.ParentHuman;
		VanillaStunTargets targets = ComputeVanillaStunTargets(ReadVanillaStun(human));
		RestoreColorControl(cam, human, in targets);
		RestoreVignette(cam, in targets);
	}

	/// <summary>
	/// Reads vanilla's effective stun level for post-process restoration (full stun when dead).
	/// </summary>
	private static float ReadVanillaStun(Human human) {
		if (!human.IsAlive() || human.DamageState == null) return 0f;
		return human.IsDead ? human.DamageState.MaxDamage : human.DamageState.Stun;
	}

	/// <summary>
	/// Restores <see cref="CameraController.CameraColorControl"/> saturation, brightness, and contrast baseline.
	/// </summary>
	private void RestoreColorControl(CameraController cam, Human human, in VanillaStunTargets targets) {
		if (cam.CameraColorControl == null) return;
		cam.CameraColorControl.Saturation = targets.Saturation;
		cam.CameraColorControl.Brightness = human != null ? targets.Brightness : 0.95f;
		if (_hasCapturedColorBaseline) {
			cam.CameraColorControl.Contrast = _vanillaContrast;
		}
	}

	/// <summary>
	/// Restores <c>CameraVignette</c> intensity, blur, and chromatic aberration baseline.
	/// </summary>
	private void RestoreVignette(CameraController cam, in VanillaStunTargets targets) {
		if (!CameraVignetteAccessor.TryGet(cam, out object vignette)) return;
		CameraVignetteAccessor.SetIntensity(vignette, targets.Vignette);
		CameraVignetteAccessor.SetBlur(vignette, targets.Blur);
		if (_hasCapturedVignetteBaseline) {
			CameraVignetteAccessor.SetChroma(vignette, _vanillaChromaticAberration);
		}
	}
}

/// <summary>
/// Compiled expression accessors for <see cref="CameraController"/>'s optional vignette component so
/// per-frame post-process updates allocate zero garbage.
/// </summary>
internal static class CameraVignetteAccessor {
	private static readonly Func<CameraController, object> GetCameraVignette = BuildCameraVignetteGetter();
	private static Action<object, float> _setIntensity;
	private static Action<object, float> _setBlur;
	private static Action<object, float> _setChroma;
	private static Func<object, float> _getChroma;
	private static bool _resolved;

	/// <summary>Resolves the live vignette component from <paramref name="cam"/> and caches field delegates once.</summary>
	public static bool TryGet(CameraController cam, out object vignette) {
		if (cam == null || GetCameraVignette == null) {
			vignette = null;
			return false;
		}
		vignette = GetCameraVignette(cam);
		if (vignette is not Object unityVignette || unityVignette == null) {
			vignette = null;
			return false;
		}

		if (!_resolved) {
			_resolved = true;
			Type t = vignette.GetType();
			_setIntensity = BuildFloatSetter(AccessTools.Field(t, "intensity"));
			_setBlur = BuildFloatSetter(AccessTools.Field(t, "blur"));
			FieldInfo chromaField = AccessTools.Field(t, "chromaticAberration");
			_setChroma = BuildFloatSetter(chromaField);
			_getChroma = BuildFloatGetter(chromaField);
		}
		return true;
	}

	/// <summary>Writes the vignette <c>intensity</c> field.</summary>
	public static void SetIntensity(object vignette, float value) {
		if (vignette != null) _setIntensity?.Invoke(vignette, value);
	}

	/// <summary>Writes the vignette <c>blur</c> field.</summary>
	public static void SetBlur(object vignette, float value) {
		if (vignette != null) _setBlur?.Invoke(vignette, value);
	}

	/// <summary>Writes the vignette <c>chromaticAberration</c> field.</summary>
	public static void SetChroma(object vignette, float value) {
		if (vignette != null) _setChroma?.Invoke(vignette, value);
	}

	/// <summary>Reads the vignette <c>chromaticAberration</c> field when available.</summary>
	public static bool TryGetChroma(object vignette, out float value) {
		if (_getChroma == null || vignette == null) {
			value = 0f;
			return false;
		}
		value = _getChroma(vignette);
		return true;
	}

	/// <summary>Compiles a getter for <c>CameraController.CameraVignette</c>.</summary>
	private static Func<CameraController, object> BuildCameraVignetteGetter() {
		FieldInfo field = AccessTools.Field(typeof(CameraController), "CameraVignette");
		if (field == null || field.IsStatic) return null;
		try {
			ParameterExpression camParam = Expression.Parameter(typeof(CameraController), "cam");
			UnaryExpression body = Expression.Convert(Expression.Field(camParam, field), typeof(object));
			return Expression.Lambda<Func<CameraController, object>>(body, camParam).Compile();
		} catch {
			return null;
		}
	}

	/// <summary>Compiles a zero-boxing setter for a float field on an erased object target.</summary>
	private static Action<object, float> BuildFloatSetter(FieldInfo field) {
		if (field == null || field.IsStatic || field.IsInitOnly || field.IsLiteral || field.FieldType != typeof(float) || field.DeclaringType == null) {
			return null;
		}
		try {
			ParameterExpression targetParam = Expression.Parameter(typeof(object), "target");
			ParameterExpression valueParam = Expression.Parameter(typeof(float), "value");
			MemberExpression fieldExpr = Expression.Field(Expression.Convert(targetParam, field.DeclaringType), field);
			return Expression.Lambda<Action<object, float>>(Expression.Assign(fieldExpr, valueParam), targetParam, valueParam).Compile();
		} catch {
			return null;
		}
	}

	/// <summary>Compiles a zero-boxing getter for a float field on an erased object target.</summary>
	private static Func<object, float> BuildFloatGetter(FieldInfo field) {
		if (field == null || field.IsStatic || field.FieldType != typeof(float) || field.DeclaringType == null) return null;
		try {
			ParameterExpression targetParam = Expression.Parameter(typeof(object), "target");
			MemberExpression fieldExpr = Expression.Field(Expression.Convert(targetParam, field.DeclaringType), field);
			return Expression.Lambda<Func<object, float>>(fieldExpr, targetParam).Compile();
		} catch {
			return null;
		}
	}
}
