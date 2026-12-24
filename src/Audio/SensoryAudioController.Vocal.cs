// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using UnityEngine;
using UnityEngine.Audio;

namespace Stationeers.SensoryKit;

/// <summary>
/// Vocal reflex arbitration and breath-channel coordination partial for <see cref="SensoryAudioController"/>.
/// </summary>
internal sealed partial class SensoryAudioController {
	/// <summary>
	/// Arbitrates queued Channel 1 episodic reflexes (<c>DryCough</c> vs <c>ColdShiver</c>):
	/// waits for an exhale cycle to finish, enforces a shared airway gap so Cold + Thirst alternate
	/// naturally across separate breath cycles, applies helmet/helium acoustics, and broadcasts in MP
	/// only when the player's exterior medium can carry sound.
	/// </summary>
	private bool TryFirePendingVocalCue(Human human) {
		if (!CanStartPendingVocalCue(human, out float masterVol)) return false;

		bool wantCough = _pendingCough;
		bool wantShiver = _pendingShiver && _resources.ColdShiver != null && human.SpeciesClass != SpeciesClass.Zrilian;
		if (!wantCough && !wantShiver) {
			_pendingShiver = false;
			return false;
		}

		// When both Cold and Thirst are active together, alternate cleanly across separate breath windows.
		bool fireCough = wantCough && (!wantShiver || !_lastVocalWasCough);
		float helmetScale = SensoryAudioAcoustics.GetLocalHelmetVocalScale();
		float heliumMult = SensoryAudioAcoustics.GetHeliumPitch(human);

		if (fireCough) {
			return TryFireCoughCue(human, helmetScale * masterVol, heliumMult);
		}
		return FireShiverCue(human, helmetScale * masterVol, heliumMult);
	}

	/// <summary>
	/// Checks whether the airway is free, sensory audio is audible, and an exhale cycle has just completed.
	/// </summary>
	private bool CanStartPendingVocalCue(Human human, out float masterVol) {
		masterVol = SensoryConfig.EffectiveSensoryAudioVolume;
		if (masterVol <= 0.001f || human == null || _vocalSource == null || !SensoryAudioAcoustics.CanUseVocalTractForReflex(human)) {
			ClearPendingVocalReflexes();
			return false;
		}
		return !ShouldHoldBreathAudio && _sharedVocalCooldown <= 0f && !human._breathIn;
	}

	/// <summary>
	/// Plays a gender-matched dry-cough clip with helium pitch scaling, holds breath audio, and broadcasts in MP.
	/// </summary>
	private bool TryFireCoughCue(Human human, float gainScale, float heliumMult) {
		_pendingCough = false;
		_lastVocalWasCough = true;
		AudioClip[] coughPool = _resources.GetCoughPool(human.Gender == Gender.Female);
		float thirstSeverity = Mathf.Clamp01(SensoryFeedbackController.CurrentSnapshot.Thirst);
		_thirstTimer = Mathf.Lerp(62f, 15f, thirstSeverity) * Random.Range(0.85f, 1.15f);

		float localVol = _pendingCoughVol * gainScale;
		if (!SensoryAudioResources.PlayRandomPitched(_vocalSource, coughPool, localVol, 0.96f * heliumMult, 1.05f * heliumMult, out byte variant, out float pitch, out float duration)) {
			return false;
		}

		_sharedVocalCooldown = MinSharedVocalGapSeconds;
		HoldBreathAudio(duration + 0.45f);
		if (SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.DryCough, variant, pitch, _pendingCoughVol);
		}
		return true;
	}

	/// <summary>
	/// Plays the cold-shiver vocal clip, holds breath audio for its duration, and broadcasts in MP.
	/// </summary>
	private bool FireShiverCue(Human human, float gainScale, float heliumMult) {
		_pendingShiver = false;
		_lastVocalWasCough = false;
		float coldSeverity = Mathf.Clamp01(SensoryFeedbackController.CurrentSnapshot.Hypothermia);
		_coldTimer = Mathf.Lerp(32f, 16f, coldSeverity) * Random.Range(0.85f, 1.15f);

		float pitchScale = heliumMult > 1f ? 1.06f : 1f;
		float pitch = Mathf.Clamp(Random.Range(0.96f, 1.04f) * pitchScale, 0.7f, 1.4f);
		_vocalSource.pitch = pitch;
		_vocalSource.PlayOneShot(_resources.ColdShiver, _pendingShiverVol * gainScale);
		_sharedVocalCooldown = MinSharedVocalGapSeconds;
		HoldBreathAudio(_resources.ColdShiver.length / Mathf.Max(0.5f, pitch) + 0.45f);
		if (SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, SensoryCueKind.ColdShiver, 0, pitch, _pendingShiverVol);
		}
		return true;
	}

	/// <summary>
	/// Mirrors the local player's active <c>_breathAudioSource</c> mixer group onto <c>_vocalSource</c>
	/// so coughs and shivers inherit vanilla's closed-helmet vs open-helmet EQ automatically.
	/// </summary>
	private void SyncVocalMixerToBreathChannel(Human human) {
		if (_vocalSource == null) return;
		AudioSource breathSrc = ResolveBreathAudioSource(human);
		AudioMixerGroup breathMixer = breathSrc != null ? breathSrc.outputAudioMixerGroup : null;
		AudioMixerGroup target = breathMixer != null ? breathMixer : _resources.SfxGroup;
		if (target != null && _vocalSource.outputAudioMixerGroup != target) {
			_vocalSource.outputAudioMixerGroup = target;
		}
	}

	/// <summary>
	/// Stops any mid-clip breath on <paramref name="human"/>'s vanilla breathing channel before a Tier 0/1 preemption.
	/// </summary>
	private static void StopActiveBreathClip(Human human) {
		AudioSource src = ResolveBreathAudioSource(human);
		if (src != null && src.isPlaying) {
			src.Stop();
		}
	}

	private static AudioSource ResolveBreathAudioSource(Human human) =>
		human != null && human._breathAudioSource != null ? human._breathAudioSource.AudioSource : null;

	/// <summary>
	/// Returns <c>true</c> while <paramref name="human"/>'s vanilla breathing audio source is mid-clip.
	/// </summary>
	private static bool IsBreathAudioPlaying(Human human) =>
		human != null && human._breathAudioSource != null && human._breathAudioSource.isPlaying;

	/// <summary>
	/// Holds off vanilla breathing audio for <paramref name="holdSeconds"/>.
	/// </summary>
	private static void HoldBreathAudio(float holdSeconds) {
		float until = Time.unscaledTime + Mathf.Max(0.25f, holdSeconds);
		if (until > _suppressBreathUntil) {
			_suppressBreathUntil = until;
		}
	}
}
