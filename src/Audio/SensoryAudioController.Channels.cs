// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Entities;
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
		SensoryAudioResources.StopLoop(_droidHumLoop);

		if (HandleOrganicDeath(human, in snap, masterVol)) return;

		TickHeartbeatAudio(in snap, masterVol);
		TickBruteImpactAudio(human, in snap, masterVol);
		TickBurnSizzleAudio(human, in snap, masterVol);

		if (snap.IsUnconscious) {
			ClearPendingVocalReflexes();
			return;
		}

		TickHungerRumbleAudio(in snap, dt, masterVol);
		TickOrganicVocalReflexes(human, in snap, dt);
	}

	/// <summary>
	/// Plays the dying exhale on the death transition frame and suppresses further organic audio while dead.
	/// </summary>
	private bool HandleOrganicDeath(Human human, in SensorySnapshot snap, float masterVol) {
		if (snap.JustDied && human != null) {
			ClearPendingVocalReflexes();
			StopActiveBreathClip(human);
			SensoryAudioResources.StopIfPlaying(_vocalSource);
			HoldBreathAudio(3.0f);
			if (SensoryAudioAcoustics.HasBreathableMedium(human)) {
				human.PlaySound(BreathOutLastBreathHash, 0.85f * masterVol, 1f);
			}
		}
		if (!snap.IsDead) return false;
		ClearPendingVocalReflexes();
		return true;
	}

	/// <summary>Clears any queued cough or shiver reflex waiting for an exhale window.</summary>
	private void ClearPendingVocalReflexes() {
		_pendingCough = false;
		_pendingShiver = false;
	}

	/// <summary>Plays S1/S2 heartbeat thumps synced to the cardiac model when severity exceeds threshold.</summary>
	private void TickHeartbeatAudio(in SensorySnapshot snap, float masterVol) {
		if (snap.SuppressHeartbeat) return;
		float torporPulse = snap.IsZrilian ? Mathf.InverseLerp(0.55f, 1.0f, snap.Hypothermia) * 0.55f : 0f;
		float hbSeverity = Mathf.Max(
			Mathf.Max(snap.Trauma, torporPulse),
			Mathf.Max(
				Mathf.InverseLerp(0.45f, 0.95f, snap.Hypoxia) * 0.85f,
				Mathf.InverseLerp(0.55f, 1.0f, snap.Hyperthermia) * 0.70f
			)
		);
		if (hbSeverity <= 0.08f || _heartbeatSource == null) return;

		float hbVol = Mathf.Lerp(0.14f, 0.62f, hbSeverity) * masterVol;
		_heartbeatSource.pitch = snap.IsZrilian ? 0.82f : 1.0f;
		if (snap.BeatS1Triggered && _resources.HeartbeatS1 != null) {
			_heartbeatSource.PlayOneShot(_resources.HeartbeatS1, hbVol);
		}
		if (snap.BeatS2Triggered && _resources.HeartbeatS2 != null) {
			_heartbeatSource.PlayOneShot(_resources.HeartbeatS2, hbVol * 0.82f);
		}
	}

	/// <summary>Plays blunt body-thud audio on Brute spikes, broadcasts in MP, and triggers a winded exhale.</summary>
	private void TickBruteImpactAudio(Human human, in SensorySnapshot snap, float masterVol) {
		if (snap.BruteHitIntensity <= 0f || _bruteCooldown > 0f) return;

		_bruteCooldown = 0.35f;
		float baseVol = Mathf.Lerp(0.28f, 0.68f, snap.BruteHitIntensity);
		if (SensoryAudioResources.PlayRandomPitched(_surfaceSource, _resources.BruteClips, baseVol * masterVol, 0.94f, 1.06f, out byte variant, out float pitch, out _)
			&& SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.BruteHit, variant, pitch, baseVol);
		}

		TryPlayWindedExhale(human, in snap, masterVol);
	}

	/// <summary>Preempts the active breath clip with a short winded exhale when struck while conscious in air.</summary>
	private void TryPlayWindedExhale(Human human, in SensorySnapshot snap, float masterVol) {
		if (snap.SuppressVocalDistress || human == null || snap.IsUnconscious || !SensoryAudioAcoustics.HasBreathableMedium(human) || human.BreathingState == BreathingState.NoAir) {
			return;
		}
		StopActiveBreathClip(human);
		SensoryAudioResources.StopIfPlaying(_vocalSource);
		human._breathIn = false; // Next regular breath after getting winded will naturally be an inhale
		HoldBreathAudio(0.90f);
		int breathHash = snap.IsFemale ? FemaleBreathOutJumpLandHash : BreathOutJumpLandHash;
		human.PlaySound(breathHash, Mathf.Lerp(0.35f, 0.75f, snap.BruteHitIntensity) * masterVol, SensoryAudioAcoustics.GetHeliumPitch(human));
	}

	/// <summary>Plays thermal scorch sizzle audio on Burn ticks and broadcasts to nearby peers in atmosphere.</summary>
	private void TickBurnSizzleAudio(Human human, in SensorySnapshot snap, float masterVol) {
		if (snap.BurnTickIntensity <= 0f || _burnCooldown > 0f) return;

		_burnCooldown = 1.65f;
		float baseVol = Mathf.Lerp(0.58f, 1.0f, snap.BurnTickIntensity);
		if (SensoryAudioResources.PlayRandomPitched(_surfaceSource, _resources.BurnClips, baseVol * masterVol, 0.95f, 1.06f, out byte variant, out float pitch, out _)
			&& SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.BurnSizzle, variant, pitch, baseVol);
		}
	}

	/// <summary>Periodically plays internal stomach-rumble audio when hungry, ducked during acute trauma/hypoxia.</summary>
	private void TickHungerRumbleAudio(in SensorySnapshot snap, float dt, float masterVol) {
		// Hunger stomach rumble, ducked during life-threatening trauma/hypoxia crisis.
		float crisisLevel = Mathf.Max(snap.Trauma, snap.Hypoxia);
		if (snap.Hunger <= 0.05f || crisisLevel >= 0.80f || _resources.StomachRumble == null) {
			_hungerTimer = Mathf.Min(_hungerTimer, 18f);
			return;
		}
		_hungerTimer -= dt;
		if (_hungerTimer > 0f) return;

		float crisisDuck = Mathf.Lerp(1.0f, 0.30f, Mathf.InverseLerp(0.45f, 0.80f, crisisLevel));
		float vol = Mathf.Lerp(0.65f, 1.0f, snap.Hunger) * crisisDuck * masterVol;
		_pitchedOneShot.pitch = Random.Range(0.95f, 1.05f);
		_pitchedOneShot.PlayOneShot(_resources.StomachRumble, vol);
		_hungerTimer = Mathf.Lerp(82f, 36f, snap.Hunger) * Random.Range(0.85f, 1.15f);
	}

	/// <summary>Queues dehydration cough and cold-shiver vocal reflexes and fires them once the airway is free.</summary>
	private void TickOrganicVocalReflexes(Human human, in SensorySnapshot snap, float dt) {
		if (snap.SuppressVocalDistress || !SensoryAudioAcoustics.CanUseVocalTractForReflex(human)) {
			ClearPendingVocalReflexes();
			return;
		}

		UpdateThirstCoughTimer(in snap, dt);
		UpdateColdShiverTimer(in snap, dt);

		if ((_pendingCough || _pendingShiver) && !ShouldHoldBreathAudio && !IsBreathAudioPlaying(human)) {
			TryFirePendingVocalCue(human);
		}
	}

	/// <summary>Advances the dehydration dry-cough timer and queues a cough reflex when due.</summary>
	private void UpdateThirstCoughTimer(in SensorySnapshot snap, float dt) {
		AudioClip[] coughPool = _resources.GetCoughPool(snap.IsFemale);
		if (snap.Thirst <= 0.05f || coughPool == null || coughPool.Length == 0) {
			_pendingCough = false;
			_thirstTimer = Mathf.Min(_thirstTimer, 18f);
			return;
		}
		_thirstTimer -= dt;
		if (_thirstTimer <= 0f) {
			_pendingCough = true;
			_pendingCoughVol = Mathf.Lerp(0.22f, 0.44f, snap.Thirst);
		}
	}

	/// <summary>Advances the Human cold-shiver timer and queues a shiver reflex when due.</summary>
	private void UpdateColdShiverTimer(in SensorySnapshot snap, float dt) {
		if (snap.IsZrilian || snap.Hypothermia <= 0.14f || _resources.ColdShiver == null) {
			_pendingShiver = false;
			_coldTimer = Mathf.Min(_coldTimer, 10f);
			return;
		}
		_coldTimer -= dt;
		if (_coldTimer <= 0f) {
			_pendingShiver = true;
			_pendingShiverVol = Mathf.Lerp(0.48f, 0.92f, snap.Hypothermia);
		}
	}

	/// <summary>
	/// Drives Channel 4 synthetic Droid cues: pitch-modulated electronics/thermal hum, cryo/load servo whine,
	/// cell voltage ripple, liquid shorting crackle, and electrical faults.
	/// </summary>
	private void TickDroidAudio(Human human, in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			SensoryAudioResources.StopLoop(_droidHumLoop);
			return;
		}

		TickDroidHumLoop(in snap, dt, masterVol, calloutDuck);
		TickDroidServoAudio(human, in snap, dt, masterVol);
		TickDroidSubmersionCrackle(in snap, dt);
		TickDroidFaultAudio(human, in snap, masterVol);
	}

	/// <summary>Modulates Droid electronics hum volume and pitch by power sag, thermal load, and cell damage.</summary>
	private void TickDroidHumLoop(in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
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
		SensoryAudioResources.UpdateLoopVolume(_droidHumLoop, targetHum, dt, fadeSpeed: 2.5f);
	}

	/// <summary>Periodically plays strained Droid actuator servo whine and broadcasts it in atmosphere.</summary>
	private void TickDroidServoAudio(Human human, in SensorySnapshot snap, float dt, float masterVol) {
		float cryoMoveStrain = snap.DroidCryoStrain * (0.35f + snap.Exertion01 * 0.65f);
		float servoDrive = Mathf.Max(Mathf.Max(snap.DroidPowerStrain, snap.DroidHullDamage), cryoMoveStrain);
		if (servoDrive <= 0.28f || _resources.DroidServo == null) {
			_droidServoTimer = Mathf.Min(_droidServoTimer, 12f);
			return;
		}

		_droidServoTimer -= dt;
		if (_droidServoTimer > 0f) return;

		float baseVol = Mathf.Lerp(0.16f, 0.38f, servoDrive);
		float pitch = Mathf.Lerp(1.0f, 0.78f, Mathf.Max(snap.DroidPowerStrain, snap.DroidCryoStrain * 0.85f));
		_pitchedOneShot.pitch = pitch;
		_pitchedOneShot.PlayOneShot(_resources.DroidServo, baseVol * masterVol);
		if (SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.DroidServo, 0, pitch, baseVol);
		}
		_droidServoTimer = Mathf.Lerp(26f, 9f, servoDrive) * Random.Range(0.8f, 1.2f);
	}

	/// <summary>Triggers intermittent radio/bus crackle bursts when a Droid is wet or running on capacitors.</summary>
	private void TickDroidSubmersionCrackle(in SensorySnapshot snap, float dt) {
		float capDrive = snap.DroidOnCapacitor ? Mathf.Clamp01(snap.StunRatio + 0.35f) : 0f;
		float shortDrive = Mathf.Max(snap.DroidSubmersion, capDrive);
		if (shortDrive <= 0.12f) {
			_submersionCrackleTimer = Mathf.Min(_submersionCrackleTimer, 3.5f);
			return;
		}
		_submersionCrackleTimer -= dt;
		if (_submersionCrackleTimer <= 0f) {
			TriggerCommsCrackle(Random.Range(0.22f, 0.50f));
			_submersionCrackleTimer = Mathf.Lerp(7.5f, 2.2f, shortDrive) * Random.Range(0.75f, 1.25f);
		}
	}

	/// <summary>Plays electrical failure audio and comms crackle on acute Droid fault spikes.</summary>
	private void TickDroidFaultAudio(Human human, in SensorySnapshot snap, float masterVol) {
		if (snap.DroidFaultIntensity <= 0.20f || _droidFaultCooldown > 0f) return;

		_droidFaultCooldown = 1.6f;
		float baseVol = Mathf.Lerp(0.30f, 0.65f, snap.DroidFaultIntensity);
		if (human != null) {
			SensoryAudioAcoustics.PlayDroidElectricalFailure(human, baseVol * masterVol);
			if (SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
				SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.DroidFault, 0, 1f, baseVol);
			}
		}
		TriggerCommsCrackle(0.55f);
	}

	/// <summary>
	/// Drives Channel 4 Poisson Geiger clicks, CRT visor static bed (ducked during suit voice alerts),
	/// and walkie-talkie comms crackle bursts.
	/// </summary>
	private void TickRadiationAndStaticAudio(in SensorySnapshot snap, float dt, float masterVol, float calloutDuck) {
		if (snap.IsDead) {
			SensoryAudioResources.UpdateLoopVolume(_visorStaticLoop, 0f, dt, 4f);
			SensoryAudioResources.UpdateLoopVolume(_commsStaticLoop, 0f, dt, 6f);
			return;
		}

		TickGeigerClicks(in snap, dt, masterVol);

		float visorStaticDrive = ComputeVisorStaticDrive(in snap);
		float targetVisorVol = visorStaticDrive > 0.04f
			? Mathf.Lerp(0.03f, 0.16f, visorStaticDrive) * calloutDuck * masterVol
			: 0f;
		SensoryAudioResources.UpdateLoopVolume(_visorStaticLoop, targetVisorVol, dt, fadeSpeed: 3.0f);

		float targetCommsVol = _commsCrackleTimer > 0f ? 0.18f * masterVol : 0f;
		SensoryAudioResources.UpdateLoopVolume(_commsStaticLoop, targetCommsVol, dt, fadeSpeed: 8.0f);
	}

	/// <summary>Emits Poisson-distributed Geiger-Müller clicks while carrying powered electronics in radiation.</summary>
	private void TickGeigerClicks(in SensorySnapshot snap, float dt, float masterVol) {
		bool hasElectronics = snap.HasPoweredOptics || snap.HasPoweredSuit || snap.IsRobot;
		if (!hasElectronics || snap.Radiation <= 0.04f || _resources.GeigerClick == null) {
			_geigerTimer = Mathf.Min(_geigerTimer, 0.15f);
			return;
		}

		_geigerTimer -= dt;
		if (_geigerTimer > 0f) return;

		float rate = Mathf.Lerp(3.5f, 36f, snap.Radiation * snap.Radiation);
		float u = Mathf.Clamp(Random.value, 0.001f, 0.999f);
		_geigerTimer = -Mathf.Log(u) / rate;

		float vol = Mathf.Lerp(0.14f, 0.42f, snap.Radiation) * masterVol * Random.Range(0.7f, 1.1f);
		_oneShot.PlayOneShot(_resources.GeigerClick, vol);
	}

	/// <summary>Computes normalised [0..1] visor/optics static drive from solar storms, radiation, and Droid shorts.</summary>
	private static float ComputeVisorStaticDrive(in SensorySnapshot snap) {
		if (!snap.HasPoweredOptics) return 0f;

		float droidShortStatic = 0f;
		if (snap.IsRobot) {
			float capStatic = snap.DroidOnCapacitor ? 0.50f : 0f;
			droidShortStatic = Mathf.Max(snap.DroidSubmersion * 0.65f, capStatic);
		}
		float envStatic = Mathf.Max(snap.SolarStormExposure * 0.85f, Mathf.InverseLerp(0.25f, 1.0f, snap.Radiation) * 0.70f);
		return Mathf.Max(envStatic, droidShortStatic);
	}

	/// <summary>
	/// Drives Channel 2 opt-in concussion tinnitus on heavy stun spikes, fading smoothly as stun recovers.
	/// </summary>
	private void TickTinnitusAudio(in SensorySnapshot snap, float dt, float masterVol) {
		if (!SensoryConfig.EffectiveSensoryTinnitus || snap.IsDead || snap.IsRobot) {
			_tinnitusLevel = 0f;
			SensoryAudioResources.UpdateLoopVolume(_tinnitusLoop, 0f, dt, fadeSpeed: 5f);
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
		SensoryAudioResources.UpdateLoopVolume(_tinnitusLoop, targetVol, dt, fadeSpeed: 3.5f);
	}

	/// <summary>
	/// Smoothly fades out all continuous loops and clears queued vocal cues when paused or disabled.
	/// </summary>
	private void SilenceLoops(float dt) {
		float clampedDt = Mathf.Min(dt, 0.1f);
		SensoryAudioResources.UpdateLoopVolume(_visorStaticLoop, 0f, clampedDt, 6f);
		SensoryAudioResources.UpdateLoopVolume(_commsStaticLoop, 0f, clampedDt, 8f);
		SensoryAudioResources.UpdateLoopVolume(_droidHumLoop, 0f, clampedDt, 6f);
		SensoryAudioResources.UpdateLoopVolume(_tinnitusLoop, 0f, clampedDt, 6f);
		ClearPendingVocalReflexes();
		ResetBreathSuppression();
	}
}
