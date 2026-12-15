// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Stationeers.SensoryKit;

/// <summary>
/// AudioClip loading/preloading, mixer routing, AudioSource creation, and loop helpers for
/// <see cref="SensoryAudioController"/>.
/// </summary>
internal sealed partial class SensoryAudioController {
	/// <summary>
	/// Loads all bundle clips once and creates procedural clips as needed.
	/// </summary>
	private void EnsureClipsLoaded() {
		if (_clipsLoaded) return;
		_clipsLoaded = true;

		_hbS1 = SensoryAudioBundle.GetClip("heartbeat_s1") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS1();
		_hbS2 = SensoryAudioBundle.GetClip("heartbeat_s2") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS2();
		_stomachRumble = SensoryAudioBundle.GetClip("stomach_rumble");
		_coldShiver = SensoryAudioBundle.GetClip("cold_shiver");
		_droidServo = SensoryAudioBundle.GetClip("droid_servo_stress");
		_suitColdBoot = SensoryAudioBundle.GetClip("suit_cold_boot");

		_coughFemClips = CollectNonNull(
			SensoryAudioBundle.GetClip("cough_fem")
		);
		_coughMascClips = CollectNonNull(
			SensoryAudioBundle.GetClip("cough_masc_1"),
			SensoryAudioBundle.GetClip("cough_masc_2")
		);
		_burnClips = CollectNonNull(
			SensoryAudioBundle.GetClip("burn_sizzle_1"),
			SensoryAudioBundle.GetClip("burn_sizzle_2")
		);
		_bruteClips = CollectNonNull(
			SensoryAudioBundle.GetClip("brute_hit_1"),
			SensoryAudioBundle.GetClip("brute_hit_2"),
			SensoryAudioBundle.GetClip("brute_hit_3"),
			SensoryAudioBundle.GetClip("brute_hit_4")
		);

		_geigerClick = SensoryProceduralAudio.CreateGeigerClick();
		_tinnitusClip = SensoryProceduralAudio.CreateTinnitusLoop();
		_commsRxBeep = SensoryProceduralAudio.CreateCommsIncomingBeep();
		_commsTxPip = SensoryProceduralAudio.CreateCommsTransmitPip();

		if (_visorStaticLoop != null) _visorStaticLoop.clip = SensoryAudioBundle.GetClip("visor_static_loop");
		if (_commsStaticLoop != null) _commsStaticLoop.clip = SensoryAudioBundle.GetClip("comms_static_loop");
		if (_droidHumLoop != null) _droidHumLoop.clip = SensoryAudioBundle.GetClip("droid_hum_loop");
		if (_tinnitusLoop != null) _tinnitusLoop.clip = _tinnitusClip;

		// Bundle clips are imported with Preload Audio Data disabled; load them now so the first
		// trigger of each cue is not silently dropped or hitched while Unity decodes on demand.
		PreloadClip(_hbS1);
		PreloadClip(_hbS2);
		PreloadClip(_stomachRumble);
		PreloadClip(_coldShiver);
		PreloadClip(_droidServo);
		PreloadClip(_suitColdBoot);
		PreloadClips(_coughFemClips);
		PreloadClips(_coughMascClips);
		PreloadClips(_burnClips);
		PreloadClips(_bruteClips);
		PreloadClip(_visorStaticLoop != null ? _visorStaticLoop.clip : null);
		PreloadClip(_commsStaticLoop != null ? _commsStaticLoop.clip : null);
		PreloadClip(_droidHumLoop != null ? _droidHumLoop.clip : null);
	}

	/// <summary>
	/// Requests synchronous decoding of <paramref name="clip"/> when its audio data is not yet loaded.
	/// </summary>
	private static void PreloadClip(AudioClip clip) {
		if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) {
			clip.LoadAudioData();
		}
	}

	/// <summary>
	/// Requests synchronous decoding of every clip in <paramref name="clips"/>.
	/// </summary>
	private static void PreloadClips(AudioClip[] clips) {
		if (clips == null) return;
		for (int i = 0; i < clips.Length; i++) {
			PreloadClip(clips[i]);
		}
	}

	/// <summary>
	/// Plays a random clip from <paramref name="clips"/> on <paramref name="source"/> with pitch variation,
	/// reporting the chosen variant index, pitch, and effective duration.
	/// </summary>
	private static bool PlayRandomPitched(
		AudioSource source,
		AudioClip[] clips,
		float volume,
		float minPitch,
		float maxPitch,
		out byte variant,
		out float pitch,
		out float duration
	) {
		variant = 0;
		pitch = 1f;
		duration = 0f;
		if (clips == null || clips.Length == 0 || source == null) return false;

		int idx = Random.Range(0, clips.Length);
		AudioClip clip = clips[idx];
		if (clip == null) return false;

		variant = (byte)idx;
		pitch = Mathf.Clamp(Random.Range(minPitch, maxPitch), 0.5f, 1.6f);
		duration = clip.length / Mathf.Max(0.5f, pitch);
		source.pitch = pitch;
		source.PlayOneShot(clip, volume);
		return true;
	}

	/// <summary>
	/// Resolves Stationeers' <c>SFX</c>, <c>External</c>, and <c>Occluded</c> <see cref="AudioMixerGroup"/>s
	/// and assigns them to sensory sources so volume sliders and <see cref="ListenerEffectManager"/> apply cleanly.
	/// </summary>
	private void EnsureMixerAssigned() {
		if (_mixerAssigned) return;
		if (!SensoryAudioMixers.EnsureResolved()) return;

		_sfxGroup = SensoryAudioMixers.Sfx;
		_externalGroup = SensoryAudioMixers.External;
		_occludedGroup = SensoryAudioMixers.Occluded;

		AssignMixer(_vocalSource, _sfxGroup);
		AssignMixer(_heartbeatSource, _sfxGroup);
		AssignMixer(_oneShot, _sfxGroup);
		AssignMixer(_pitchedOneShot, _sfxGroup);
		AssignMixer(_surfaceSource, _sfxGroup);
		AssignMixer(_bootSource, _sfxGroup);
		AssignMixer(_visorStaticLoop, _sfxGroup);
		AssignMixer(_commsStaticLoop, _sfxGroup);
		AssignMixer(_droidHumLoop, _sfxGroup);
		AssignMixer(_tinnitusLoop, _sfxGroup);
		AssignMixer(_remote3DSource, _externalGroup ?? _sfxGroup);
		_mixerAssigned = true;
	}

	/// <summary>
	/// Assigns <paramref name="group"/> to <paramref name="source"/> when non-null.
	/// </summary>
	private static void AssignMixer(AudioSource source, AudioMixerGroup group) {
		if (source != null) {
			source.outputAudioMixerGroup = group;
		}
	}

	/// <summary>
	/// Creates a non-spatial 2D <see cref="AudioSource"/> attached to <paramref name="host"/>.
	/// </summary>
	private static AudioSource Create2DSource(GameObject host, bool loop) {
		AudioSource src = host.AddComponent<AudioSource>();
		src.playOnAwake = false;
		src.loop = loop;
		src.spatialBlend = 0f;
		src.bypassReverbZones = true;
		src.volume = loop ? 0f : 1f;
		return src;
	}

	/// <summary>
	/// Smoothly fades a looping <see cref="AudioSource"/> towards <paramref name="targetVol"/>,
	/// starting and stopping playback cleanly to avoid idle DSP cost.
	/// </summary>
	private static void UpdateLoopVolume(AudioSource src, float targetVol, float dt, float fadeSpeed) {
		if (src == null || src.clip == null) return;
		if (targetVol > 0.002f) {
			if (!src.isPlaying) {
				src.volume = 0f;
				src.Play();
			}
			src.volume = Mathf.MoveTowards(src.volume, targetVol, dt * fadeSpeed);
		} else if (src.isPlaying) {
			src.volume = Mathf.MoveTowards(src.volume, 0f, dt * fadeSpeed);
			if (src.volume <= 0.001f) {
				src.Stop();
			}
		}
	}

	/// <summary>
	/// Immediately stops a looping <see cref="AudioSource"/>.
	/// </summary>
	private static void StopLoop(AudioSource src) {
		if (src == null) return;
		if (src.isPlaying) src.Stop();
		src.volume = 0f;
	}

	/// <summary>
	/// Filters out <c>null</c> entries from a candidate clip list.
	/// </summary>
	private static AudioClip[] CollectNonNull(params AudioClip[] candidates) {
		int count = 0;
		for (int i = 0; i < candidates.Length; i++) {
			if (candidates[i] != null) count++;
		}
		AudioClip[] result = new AudioClip[count];
		int idx = 0;
		for (int i = 0; i < candidates.Length; i++) {
			if (candidates[i] != null) result[idx++] = candidates[i];
		}
		return result;
	}

	/// <summary>
	/// Destroys a procedurally generated <see cref="AudioClip"/> and clears the reference.
	/// </summary>
	private static void DestroyProceduralClip(ref AudioClip clip) {
		if (clip != null) {
			Object.Destroy(clip);
			clip = null;
		}
	}
}
