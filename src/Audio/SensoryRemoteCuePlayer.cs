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
	private const int VoicePoolSize = 4;

	private GameObject[] _voiceHosts;
	private AudioSource[] _voices;
	private int _nextVoiceCursor;

	/// <summary>Pooled 3D <see cref="AudioSource"/> voices used for simultaneous remote cues.</summary>
	public AudioSource[] Sources => _voices;

	/// <summary>
	/// Creates the pooled child 3D remote audio hosts under <paramref name="parent"/>.
	/// </summary>
	public void Initialise(Transform parent) {
		if (GameManager.IsBatchMode || parent == null || _voices != null) return;
		_voiceHosts = new GameObject[VoicePoolSize];
		_voices = new AudioSource[VoicePoolSize];
		for (int i = 0; i < VoicePoolSize; i++) {
			GameObject host = new($"SensoryKit_SensoryRemote3DAudio_{i}");
			host.transform.SetParent(parent, worldPositionStays: false);
			AudioSource src = host.AddComponent<AudioSource>();
			src.playOnAwake = false;
			src.loop = false;
			src.spatialBlend = 1f;
			src.minDistance = 1.2f;
			src.maxDistance = RemoteMaxAudibleRange;
			src.rolloffMode = AudioRolloffMode.Logarithmic;
			_voiceHosts[i] = host;
			_voices[i] = src;
		}
		_nextVoiceCursor = 0;
	}

	/// <summary>
	/// Stops all active 3D remote playback voices on session reset.
	/// </summary>
	public void Stop() {
		if (_voices == null) return;
		for (int i = 0; i < _voices.Length; i++) {
			SensoryAudioResources.StopIfPlaying(_voices[i]);
		}
	}

	/// <summary>
	/// Clears references when the parent audio host is destroyed.
	/// </summary>
	public void ClearReferences() {
		_voiceHosts = null;
		_voices = null;
		_nextVoiceCursor = 0;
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
		if (GameManager.IsBatchMode || _voices == null || !sourceHuman.IsAlive() || WorldManager.IsGamePaused) {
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
	/// Acquires an idle 3D voice from the pool, or steals the oldest round-robin voice if all are busy.
	/// </summary>
	private int AcquireVoiceIndex() {
		for (int i = 0; i < _voices.Length; i++) {
			int idx = (_nextVoiceCursor + i) % _voices.Length;
			AudioSource candidate = _voices[idx];
			if (candidate != null && !candidate.isPlaying) {
				_nextVoiceCursor = (idx + 1) % _voices.Length;
				return idx;
			}
		}
		int stolen = _nextVoiceCursor;
		_nextVoiceCursor = (_nextVoiceCursor + 1) % _voices.Length;
		return stolen;
	}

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

		int voiceIdx = AcquireVoiceIndex();
		GameObject host = _voiceHosts[voiceIdx];
		AudioSource voice = _voices[voiceIdx];
		if (host == null || voice == null) return;

		AudioMixerGroup targetMixer = ResolveTargetMixer(resources, useOccludedMixer);
		if (targetMixer != null && voice.outputAudioMixerGroup != targetMixer) {
			voice.outputAudioMixerGroup = targetMixer;
		}

		if (voice.isPlaying) {
			voice.Stop();
		}
		host.transform.position = sourcePos;
		voice.clip = clip;
		voice.pitch = Mathf.Clamp(pitch, 0.5f, 1.6f);
		voice.volume = Mathf.Clamp01(finalGain);
		voice.Play();
	}

	/// <summary>
	/// Selects the occluded, external, or SFX mixer group for a remote spatial cue.
	/// </summary>
	private static AudioMixerGroup ResolveTargetMixer(SensoryAudioResources resources, bool useOccludedMixer) {
		if (useOccludedMixer && resources.OccludedGroup != null) {
			return resources.OccludedGroup;
		}
		return resources.ExternalGroup != null ? resources.ExternalGroup : resources.SfxGroup;
	}
}
