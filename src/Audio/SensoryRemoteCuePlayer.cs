// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using Stationeers.ModKit;
using UnityEngine;
using UnityEngine.Audio;

namespace Stationeers.SensoryKit;

/// <summary>
/// Handles 3D multiplayer remote-cue playback using <see cref="SensoryAudioAcoustics"/>
/// for medium pressure, helmet muffling, and occlusion attenuation.
/// </summary>
internal sealed class SensoryRemoteCuePlayer {
	private const float RemoteMaxAudibleRange = 18f;
	private const float RemoteMaxAudibleRangeSq = RemoteMaxAudibleRange * RemoteMaxAudibleRange;

	private GameObject _remote3DHost;
	private AudioSource _remote3DSource;

	/// <summary>Underlying 3D <see cref="AudioSource"/> used for remote cues.</summary>
	public AudioSource Source => _remote3DSource;

	/// <summary>
	/// Creates the child 3D remote audio host under <paramref name="parent"/>.
	/// </summary>
	public void Initialise(Transform parent) {
		if (_remote3DHost != null) return;
		_remote3DHost = new GameObject("SensoryKit_SensoryRemote3DAudio");
		_remote3DHost.transform.SetParent(parent, worldPositionStays: false);
		_remote3DSource = _remote3DHost.AddComponent<AudioSource>();
		_remote3DSource.playOnAwake = false;
		_remote3DSource.loop = false;
		_remote3DSource.spatialBlend = 1f;
		_remote3DSource.minDistance = 1.2f;
		_remote3DSource.maxDistance = RemoteMaxAudibleRange;
		_remote3DSource.rolloffMode = AudioRolloffMode.Logarithmic;
	}

	/// <summary>
	/// Stops active 3D remote playback on session reset.
	/// </summary>
	public void Stop() => SensoryAudioResources.StopIfPlaying(_remote3DSource);

	/// <summary>
	/// Clears references when the parent audio host is destroyed.
	/// </summary>
	public void ClearReferences() {
		_remote3DHost = null;
		_remote3DSource = null;
	}

	/// <summary>
	/// Plays a broadcast external sensory cue at <paramref name="sourceHuman"/>'s world position in 3D space.
	/// </summary>
	public void PlayRemoteCue(
		Human sourceHuman,
		SensoryCueKind cueKind,
		byte variant,
		float pitch,
		float volume,
		SensoryAudioResources resources,
		Action ensureReady
	) {
		if (!CanAttemptRemoteCue(sourceHuman, out Human localHuman, out float masterVol)) return;

		Vector3 sourcePos = sourceHuman.Position + Vector3.up * 1.3f;
		Vector3 listenerPos = GetListenerPosition(localHuman);
		if ((sourcePos - listenerPos).sqrMagnitude > RemoteMaxAudibleRangeSq) return;

		bool isVocalCue = cueKind is SensoryCueKind.DryCough or SensoryCueKind.ColdShiver;
		if (!SensoryAudioAcoustics.TryComputePathPressureKpa(sourceHuman, localHuman, sourcePos, listenerPos, isVocalCue, out float minPathKpa)) {
			return;
		}

		ensureReady();
		SensoryAudioAcoustics.ComputeRemoteAcoustics(
			sourceHuman,
			localHuman,
			sourcePos,
			listenerPos,
			isVocalCue,
			minPathKpa,
			volume,
			masterVol,
			out float finalGain,
			out bool useOccludedMixer
		);
		if (finalGain <= 0.002f) return;

		DispatchRemoteAudio(sourceHuman, cueKind, variant, pitch, finalGain, sourcePos, useOccludedMixer, resources);
	}

	/// <summary>
	/// Validates that remote playback is permitted, non-paused, audible, and originates from a different player.
	/// </summary>
	private bool CanAttemptRemoteCue(Human sourceHuman, out Human localHuman, out float masterVol) {
		localHuman = null;
		masterVol = 0f;
		if (GameManager.IsBatchMode || _remote3DSource == null || !sourceHuman.IsAlive() || WorldManager.IsGamePaused) {
			return false;
		}
		masterVol = SensoryConfig.EffectiveSensoryAudioVolume;
		if (masterVol <= 0.001f) return false;

		localHuman = InventoryManager.ParentHuman;
		return localHuman.IsAlive() && !ReferenceEquals(localHuman, sourceHuman);
	}

	/// <summary>
	/// Returns the active camera position, falling back to <paramref name="localHuman"/>'s approximate head height.
	/// </summary>
	private static Vector3 GetListenerPosition(Human localHuman) =>
		CameraController.Instance != null
			? CameraController.Instance.MainCameraPosition
			: localHuman.Position + Vector3.up * 1.5f;

	/// <summary>
	/// Routes and plays the resolved remote clip (or vanilla Droid electrical failure sound) in 3D space.
	/// </summary>
	private void DispatchRemoteAudio(
		Human sourceHuman,
		SensoryCueKind cueKind,
		byte variant,
		float pitch,
		float finalGain,
		Vector3 sourcePos,
		bool useOccludedMixer,
		SensoryAudioResources resources
	) {
		if (cueKind == SensoryCueKind.DroidFault) {
			SensoryAudioAcoustics.PlayDroidElectricalFailure(sourceHuman, finalGain);
			return;
		}

		AudioClip clip = resources.ResolveRemoteClip(sourceHuman.Gender == Gender.Female, cueKind, variant);
		if (clip == null) return;

		AudioMixerGroup targetMixer = useOccludedMixer
			? (resources.OccludedGroup ?? resources.ExternalGroup ?? resources.SfxGroup)
			: (resources.ExternalGroup ?? resources.SfxGroup);
		if (targetMixer != null && _remote3DSource.outputAudioMixerGroup != targetMixer) {
			_remote3DSource.outputAudioMixerGroup = targetMixer;
		}

		_remote3DHost.transform.position = sourcePos;
		_remote3DSource.pitch = Mathf.Clamp(pitch, 0.5f, 1.6f);
		_remote3DSource.PlayOneShot(clip, finalGain);
	}
}
