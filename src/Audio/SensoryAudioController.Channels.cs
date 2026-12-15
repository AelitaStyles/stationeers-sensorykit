// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Util;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Per-channel audio tick loops (organic, Droid, radiation/static, tinnitus, and loop silencing)
/// for <see cref="SensoryAudioController"/>.
/// </summary>
internal sealed partial class SensoryAudioController {
	/// <summary>
	/// Drives organic cues across Channel 1 (vocal tract), Channel 2 (visceral), and Channel 3 (surface hits).
	/// </summary>
	private void TickOrganicAudio(Human human, in SensorySnapshot snap, float dt, float masterVol) {
		StopLoop(_droidHumLoop);

		// Tier 0 (Channel 1): Death preempts the vocal tract permanently.
		if (snap.JustDied && human != null) {
			_pendingCough = false;
			_pendingShiver = false;
			StopActiveBreathClip(human);
			if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
			HoldBreathAudio(3.0f);
			if (HasBreathableMedium(human)) {
				human.PlaySound(BreathOutLastBreathHash, 0.85f * masterVol, 1f);
			}
		}
		if (snap.IsDead) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// Channel 2 (Visceral): Live BPM-synced Heartbeat (trauma, severe hypoxia, critical heat, or deep Zrilian torpor)
		float torporPulse = snap.IsZrilian ? Mathf.InverseLerp(0.55f, 1.0f, snap.Hypothermia) * 0.55f : 0f;
		float hbSeverity = Mathf.Max(
			Mathf.Max(snap.Trauma, torporPulse),
			Mathf.Max(
				Mathf.InverseLerp(0.45f, 0.95f, snap.Hypoxia) * 0.85f,
				Mathf.InverseLerp(0.55f, 1.0f, snap.Hyperthermia) * 0.70f
			)
		);
		if (hbSeverity > 0.08f && _heartbeatSource != null) {
			float hbVol = Mathf.Lerp(0.14f, 0.62f, hbSeverity) * masterVol;
			_heartbeatSource.pitch = snap.IsZrilian ? 0.82f : 1.0f;
			if (snap.BeatS1Triggered && _hbS1 != null) {
				_heartbeatSource.PlayOneShot(_hbS1, hbVol);
			}
			if (snap.BeatS2Triggered && _hbS2 != null) {
				_heartbeatSource.PlayOneShot(_hbS2, hbVol * 0.82f);
			}
		}

		// Channel 3 (Surface) + Tier 1 (Channel 1): Sudden Brute Trauma (body thud + winded vocal exhale)
		if (snap.BruteHitIntensity > 0f && _bruteCooldown <= 0f) {
			_bruteCooldown = 0.35f;
			float baseVol = Mathf.Lerp(0.28f, 0.68f, snap.BruteHitIntensity);
			if (PlayRandomPitched(_surfaceSource, _bruteClips, baseVol * masterVol, 0.94f, 1.06f, out byte variant, out float pitch, out _)
				&& HasAudibleWorldAtmosphere(human)) {
				SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.BruteHit, variant, pitch, baseVol);
			}
			if (human != null && !snap.IsUnconscious && HasBreathableMedium(human) && human.BreathingState != BreathingState.NoAir) {
				StopActiveBreathClip(human);
				if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
				human._breathIn = false; // Next regular breath after getting winded will naturally be an inhale
				HoldBreathAudio(0.90f);
				int breathHash = snap.IsFemale ? FemaleBreathOutJumpLandHash : BreathOutJumpLandHash;
				human.PlaySound(breathHash, Mathf.Lerp(0.35f, 0.75f, snap.BruteHitIntensity) * masterVol, GetHeliumPitch(human));
			}
		}

		// Channel 3 (Surface): Active Burn Sizzle
		if (snap.BurnTickIntensity > 0f && _burnCooldown <= 0f) {
			_burnCooldown = 1.65f;
			float baseVol = Mathf.Lerp(0.58f, 1.0f, snap.BurnTickIntensity);
			if (PlayRandomPitched(_surfaceSource, _burnClips, baseVol * masterVol, 0.95f, 1.06f, out byte variant, out float pitch, out _)
				&& HasAudibleWorldAtmosphere(human)) {
				SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.BurnSizzle, variant, pitch, baseVol);
			}
		}

		if (snap.IsUnconscious) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// Channel 2 (Visceral): Hunger stomach rumble, ducked during life-threatening trauma/hypoxia crisis.
		float crisisLevel = Mathf.Max(snap.Trauma, snap.Hypoxia);
		if (snap.Hunger > 0.05f && crisisLevel < 0.80f && _stomachRumble != null) {
			_hungerTimer -= dt;
			if (_hungerTimer <= 0f) {
				float crisisDuck = Mathf.Lerp(1.0f, 0.30f, Mathf.InverseLerp(0.45f, 0.80f, crisisLevel));
				float vol = Mathf.Lerp(0.65f, 1.0f, snap.Hunger) * crisisDuck * masterVol;
				_pitchedOneShot.pitch = Random.Range(0.95f, 1.05f);
				_pitchedOneShot.PlayOneShot(_stomachRumble, vol);
				_hungerTimer = Mathf.Lerp(82f, 36f, snap.Hunger) * Random.Range(0.85f, 1.15f);
			}
		} else {
			_hungerTimer = Mathf.Min(_hungerTimer, 18f);
		}

		// Tier 3 (Channel 1, Single Vocal Tract Arbiter): yield completely during vacuum or emergency suffocation.
		if (!CanUseVocalTractForReflex(human)) {
			_pendingCough = false;
			_pendingShiver = false;
			return;
		}

		// 5. Thirst: gender-matched dry cough (< 30% hydration).
		AudioClip[] coughPool = GetCoughPool(snap.IsFemale);
		if (snap.Thirst > 0.05f && coughPool != null && coughPool.Length > 0) {
			_thirstTimer -= dt;
			if (_thirstTimer <= 0f) {
				_pendingCough = true;
				_pendingCoughVol = Mathf.Lerp(0.22f, 0.44f, snap.Thirst);
				_pendingIsFemale = snap.IsFemale;
				_pendingMasterVol = masterVol;
			}
		} else {
			_pendingCough = false;
			_thirstTimer = Mathf.Min(_thirstTimer, 18f);
		}

		// 6. Cold: mammalian shiver (< 8 °C; ectothermic Zrilians enter silent brumation instead).
		if (!snap.IsZrilian && snap.Hypothermia > 0.14f && _coldShiver != null) {
			_coldTimer -= dt;
			if (_coldTimer <= 0f) {
				_pendingShiver = true;
				_pendingShiverVol = Mathf.Lerp(0.48f, 0.92f, snap.Hypothermia);
				_pendingIsFemale = snap.IsFemale;
				_pendingMasterVol = masterVol;
			}
		} else {
			_pendingShiver = false;
			_coldTimer = Mathf.Min(_coldTimer, 10f);
		}

		if ((_pendingCough || _pendingShiver) && !ShouldHoldBreathAudio && !IsBreathAudioPlaying(human)) {
			TryFirePendingVocalCue(human);
		}
	}

	/// <summary>
	/// Drives Channel 4 synthetic Droid cues: pitch-modulated electronics/thermal hum, cryo/load servo whine,
	/// cell voltage ripple, liquid shorting crackle, and electrical faults.
	/// </summary>
	private void TickDroidAudio(Human human, in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			StopLoop(_droidHumLoop);
			return;
		}

		float strain = Mathf.Max(
			Mathf.Max(snap.DroidPowerStrain, snap.DroidHullDamage),
			Mathf.Max(snap.DroidCellDamage * 0.80f, Mathf.Max(snap.DroidHeatStrain * 0.85f, snap.DroidCryoStrain * 0.55f))
		);

		float targetHum = strain > 0.05f ? Mathf.Lerp(0.05f, 0.25f, strain) * calloutDuck * masterVol : 0f;
		if (_droidHumLoop != null && targetHum > 0.002f) {
			float sagPitch = Mathf.Lerp(1.0f, 0.78f, Mathf.Max(snap.DroidPowerStrain, snap.DroidCryoStrain * 0.65f));
			float heatPitch = snap.DroidHeatStrain * 0.09f;
			float cellWarble = snap.DroidCellDamage > 0.05f
				? (Mathf.PerlinNoise(Time.unscaledTime * 14f, 9.3f) - 0.5f) * 0.12f * snap.DroidCellDamage
				: 0f;
			_droidHumLoop.pitch = Mathf.Clamp(sagPitch + heatPitch + cellWarble, 0.70f, 1.18f);
		}
		UpdateLoopVolume(_droidHumLoop, targetHum, dt, fadeSpeed: 2.5f);

		float cryoMoveStrain = snap.DroidCryoStrain * (0.35f + snap.Exertion01 * 0.65f);
		float servoDrive = Mathf.Max(Mathf.Max(snap.DroidPowerStrain, snap.DroidHullDamage), cryoMoveStrain);
		if (servoDrive > 0.28f && _droidServo != null) {
			_droidServoTimer -= dt;
			if (_droidServoTimer <= 0f) {
				float baseVol = Mathf.Lerp(0.16f, 0.38f, servoDrive);
				float pitch = Mathf.Lerp(1.0f, 0.78f, Mathf.Max(snap.DroidPowerStrain, snap.DroidCryoStrain * 0.85f));
				_pitchedOneShot.pitch = pitch;
				_pitchedOneShot.PlayOneShot(_droidServo, baseVol * masterVol);
				if (HasAudibleWorldAtmosphere(human)) {
					SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.DroidServo, 0, pitch, baseVol);
				}
				_droidServoTimer = Mathf.Lerp(26f, 9f, servoDrive) * Random.Range(0.8f, 1.2f);
			}
		} else {
			_droidServoTimer = Mathf.Min(_droidServoTimer, 12f);
		}

		float shortDrive = Mathf.Max(snap.DroidSubmersion, snap.DroidOnCapacitor ? Mathf.Clamp01(snap.StunRatio + 0.35f) : 0f);
		if (shortDrive > 0.12f) {
			_submersionCrackleTimer -= dt;
			if (_submersionCrackleTimer <= 0f) {
				TriggerCommsCrackle(Random.Range(0.22f, 0.50f));
				_submersionCrackleTimer = Mathf.Lerp(7.5f, 2.2f, shortDrive) * Random.Range(0.75f, 1.25f);
			}
		} else {
			_submersionCrackleTimer = Mathf.Min(_submersionCrackleTimer, 3.5f);
		}

		if (snap.DroidFaultIntensity > 0.20f && _droidFaultCooldown <= 0f) {
			_droidFaultCooldown = 1.6f;
			float baseVol = Mathf.Lerp(0.30f, 0.65f, snap.DroidFaultIntensity);
			if (human != null) {
				human.PlaySound(Defines.Sounds.ElectricalFailure, baseVol * masterVol, 1f);
				if (HasAudibleWorldAtmosphere(human)) {
					SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.DroidFault, 0, 1f, baseVol);
				}
			}
			TriggerCommsCrackle(0.55f);
		}
	}

	/// <summary>
	/// Drives Channel 4 Poisson Geiger clicks, CRT visor static bed (ducked during suit voice alerts),
	/// and walkie-talkie comms crackle bursts.
	/// </summary>
	private void TickRadiationAndStaticAudio(in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			UpdateLoopVolume(_visorStaticLoop, 0f, dt, 4f);
			UpdateLoopVolume(_commsStaticLoop, 0f, dt, 6f);
			return;
		}

		bool hasElectronics = snap.HasPoweredOptics || snap.HasPoweredSuit || snap.IsRobot;
		if (hasElectronics && snap.Radiation > 0.04f && _geigerClick != null) {
			_geigerTimer -= dt;
			if (_geigerTimer <= 0f) {
				float rate = Mathf.Lerp(3.5f, 36f, snap.Radiation * snap.Radiation);
				float u = Mathf.Clamp(Random.value, 0.001f, 0.999f);
				_geigerTimer = -Mathf.Log(u) / rate;

				float vol = Mathf.Lerp(0.14f, 0.42f, snap.Radiation) * masterVol * Random.Range(0.7f, 1.1f);
				_oneShot.PlayOneShot(_geigerClick, vol);
			}
		} else {
			_geigerTimer = Mathf.Min(_geigerTimer, 0.15f);
		}

		float droidShortStatic = snap.IsRobot
			? Mathf.Max(snap.DroidSubmersion * 0.65f, snap.DroidOnCapacitor ? 0.50f : 0f)
			: 0f;
		float visorStaticDrive = snap.HasPoweredOptics
			? Mathf.Max(
				Mathf.Max(snap.SolarStormExposure * 0.85f, Mathf.InverseLerp(0.25f, 1.0f, snap.Radiation) * 0.70f),
				droidShortStatic
			)
			: 0f;
		float targetVisorVol = visorStaticDrive > 0.04f
			? Mathf.Lerp(0.03f, 0.16f, visorStaticDrive) * calloutDuck * masterVol
			: 0f;
		UpdateLoopVolume(_visorStaticLoop, targetVisorVol, dt, fadeSpeed: 3.0f);

		float targetCommsVol = _commsCrackleTimer > 0f ? 0.18f * masterVol : 0f;
		UpdateLoopVolume(_commsStaticLoop, targetCommsVol, dt, fadeSpeed: 8.0f);
	}

	/// <summary>
	/// Drives Channel 2 opt-in concussion tinnitus on heavy stun spikes, fading smoothly as stun recovers.
	/// </summary>
	private void TickTinnitusAudio(in SensorySnapshot snap, float dt, float masterVol) {
		if (!SensoryConfig.EffectiveSensoryTinnitus || snap.IsDead || snap.IsRobot) {
			_tinnitusLevel = 0f;
			UpdateLoopVolume(_tinnitusLoop, 0f, dt, fadeSpeed: 5f);
			return;
		}

		if (snap.StunSpikeIntensity > 0.25f) {
			_tinnitusLevel = Mathf.Max(_tinnitusLevel, snap.StunSpikeIntensity);
		}
		if (snap.StunRatio > 0.50f) {
			_tinnitusLevel = Mathf.Max(_tinnitusLevel, Mathf.InverseLerp(0.50f, 0.95f, snap.StunRatio) * 0.75f);
		}

		_tinnitusLevel = Mathf.MoveTowards(_tinnitusLevel, 0f, dt * 0.18f);
		float targetVol = _tinnitusLevel > 0.02f ? _tinnitusLevel * 0.30f * masterVol : 0f;
		UpdateLoopVolume(_tinnitusLoop, targetVol, dt, fadeSpeed: 3.5f);
	}

	/// <summary>
	/// Smoothly fades out all continuous loops and clears queued vocal cues when paused or disabled.
	/// </summary>
	private void SilenceLoops(float dt) {
		float clampedDt = Mathf.Min(dt, 0.1f);
		UpdateLoopVolume(_visorStaticLoop, 0f, clampedDt, 6f);
		UpdateLoopVolume(_commsStaticLoop, 0f, clampedDt, 8f);
		UpdateLoopVolume(_droidHumLoop, 0f, clampedDt, 6f);
		UpdateLoopVolume(_tinnitusLoop, 0f, clampedDt, 6f);
		_pendingCough = false;
		_pendingShiver = false;
	}
}
