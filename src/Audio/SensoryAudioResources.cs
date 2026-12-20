// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Stationeers.SensoryKit;

/// <summary>
/// Manages bundle and procedural <see cref="AudioClip"/> caching, preloading, mixer group routing,
/// and playback utilities for <see cref="SensoryAudioController"/>.
/// </summary>
internal sealed class SensoryAudioResources : IDisposable {
	private bool _clipsLoaded;
	private bool _mixerAssigned;

	/// <summary>Primary SFX mixer group used for local 2D sensory sources.</summary>
	public AudioMixerGroup SfxGroup { get; private set; }

	/// <summary>External world mixer group used for unoccluded 3D remote cues.</summary>
	public AudioMixerGroup ExternalGroup { get; private set; }

	/// <summary>Muffled/occluded mixer group used for wall- or helmet-occluded 3D remote cues.</summary>
	public AudioMixerGroup OccludedGroup { get; private set; }

	/// <summary>S1 ("lub") heartbeat clip (bundle asset or procedural fallback).</summary>
	public AudioClip HeartbeatS1 { get; private set; }

	/// <summary>S2 ("dub") heartbeat clip (bundle asset or procedural fallback).</summary>
	public AudioClip HeartbeatS2 { get; private set; }

	/// <summary>Internal hunger stomach-rumble clip.</summary>
	public AudioClip StomachRumble { get; private set; }

	/// <summary>Cold shiver vocal clip.</summary>
	public AudioClip ColdShiver { get; private set; }

	/// <summary>Female dry-cough clip variants.</summary>
	public AudioClip[] CoughFemClips { get; private set; }

	/// <summary>Male dry-cough clip variants.</summary>
	public AudioClip[] CoughMascClips { get; private set; }

	/// <summary>Thermal burn sizzle clip variants.</summary>
	public AudioClip[] BurnClips { get; private set; }

	/// <summary>Blunt impact body-thud clip variants.</summary>
	public AudioClip[] BruteClips { get; private set; }

	/// <summary>Droid strained servo whine clip.</summary>
	public AudioClip DroidServo { get; private set; }

	/// <summary>Suit and Droid cold-boot POST spin-up clip.</summary>
	public AudioClip SuitColdBoot { get; private set; }

	/// <summary>Procedural Geiger-Müller radiation click clip.</summary>
	public AudioClip GeigerClick { get; private set; }

	/// <summary>Procedural looping high-frequency concussion tinnitus clip.</summary>
	public AudioClip TinnitusClip { get; private set; }

	/// <summary>Procedural incoming VHF two-tone comms beep clip.</summary>
	public AudioClip CommsRxBeep { get; private set; }

	/// <summary>Procedural outgoing PTT Quindar release pip clip.</summary>
	public AudioClip CommsTxPip { get; private set; }

	/// <summary>
	/// Loads all bundle clips once, creates procedural fallbacks, binds loop clips, and preloads audio data.
	/// </summary>
	public void EnsureClipsLoaded(
		AudioSource visorStaticLoop,
		AudioSource commsStaticLoop,
		AudioSource droidHumLoop,
		AudioSource tinnitusLoop
	) {
		if (_clipsLoaded) return;
		_clipsLoaded = true;

		LoadBundleClips();
		LoadProceduralClips();
		BindLoopClips(visorStaticLoop, commsStaticLoop, droidHumLoop, tinnitusLoop);
		PreloadAllClips(visorStaticLoop, commsStaticLoop, droidHumLoop);
	}

	/// <summary>
	/// Loads all one-shot clips from the embedded audio pack/bundle with procedural heartbeat fallbacks.
	/// </summary>
	private void LoadBundleClips() {
		HeartbeatS1 = SensoryAudioBundle.GetClip("heartbeat_s1") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS1();
		HeartbeatS2 = SensoryAudioBundle.GetClip("heartbeat_s2") ?? SensoryProceduralAudio.CreateFallbackHeartbeatS2();
		StomachRumble = SensoryAudioBundle.GetClip("stomach_rumble");
		ColdShiver = SensoryAudioBundle.GetClip("cold_shiver");
		DroidServo = SensoryAudioBundle.GetClip("droid_servo_stress");
		SuitColdBoot = SensoryAudioBundle.GetClip("suit_cold_boot");

		CoughFemClips = CollectNonNull(SensoryAudioBundle.GetClip("cough_fem"));
		CoughMascClips = CollectNonNull(
			SensoryAudioBundle.GetClip("cough_masc_1"),
			SensoryAudioBundle.GetClip("cough_masc_2")
		);
		BurnClips = CollectNonNull(
			SensoryAudioBundle.GetClip("burn_sizzle_1"),
			SensoryAudioBundle.GetClip("burn_sizzle_2")
		);
		BruteClips = CollectNonNull(
			SensoryAudioBundle.GetClip("brute_hit_1"),
			SensoryAudioBundle.GetClip("brute_hit_2"),
			SensoryAudioBundle.GetClip("brute_hit_3"),
			SensoryAudioBundle.GetClip("brute_hit_4")
		);
	}

	/// <summary>
	/// Synthesises procedural audio clips for Geiger clicks, tinnitus, and VHF comms tones.
	/// </summary>
	private void LoadProceduralClips() {
		GeigerClick = SensoryProceduralAudio.CreateGeigerClick();
		TinnitusClip = SensoryProceduralAudio.CreateTinnitusLoop();
		CommsRxBeep = SensoryProceduralAudio.CreateCommsIncomingBeep();
		CommsTxPip = SensoryProceduralAudio.CreateCommsTransmitPip();
	}

	/// <summary>
	/// Assigns looping clips to the continuous static, Droid hum, and tinnitus <see cref="AudioSource"/>s.
	/// </summary>
	private void BindLoopClips(
		AudioSource visorStaticLoop,
		AudioSource commsStaticLoop,
		AudioSource droidHumLoop,
		AudioSource tinnitusLoop
	) {
		AssignClip(visorStaticLoop, SensoryAudioBundle.GetClip("visor_static_loop"));
		AssignClip(commsStaticLoop, SensoryAudioBundle.GetClip("comms_static_loop"));
		AssignClip(droidHumLoop, SensoryAudioBundle.GetClip("droid_hum_loop"));
		AssignClip(tinnitusLoop, TinnitusClip);
	}

	/// <summary>
	/// Eagerly decodes bundle clips so their first playback trigger never hitches or drops.
	/// </summary>
	private void PreloadAllClips(AudioSource visorStaticLoop, AudioSource commsStaticLoop, AudioSource droidHumLoop) {
		// Bundle clips are imported with Preload Audio Data disabled; load them now so the first
		// trigger of each cue is not silently dropped or hitched while Unity decodes on demand.
		PreloadClip(HeartbeatS1);
		PreloadClip(HeartbeatS2);
		PreloadClip(StomachRumble);
		PreloadClip(ColdShiver);
		PreloadClip(DroidServo);
		PreloadClip(SuitColdBoot);
		PreloadClips(CoughFemClips);
		PreloadClips(CoughMascClips);
		PreloadClips(BurnClips);
		PreloadClips(BruteClips);
		PreloadClip(visorStaticLoop?.clip);
		PreloadClip(commsStaticLoop?.clip);
		PreloadClip(droidHumLoop?.clip);
	}

	/// <summary>
	/// Resolves Stationeers' <c>SFX</c>, <c>External</c>, and <c>Occluded</c> mixer groups
	/// and assigns them to the supplied 2D sources and 3D remote source.
	/// </summary>
	public void EnsureMixerAssigned(AudioSource[] localSources, AudioSource remote3DSource) {
		if (_mixerAssigned || !SensoryAudioMixers.EnsureResolved()) return;

		SfxGroup = SensoryAudioMixers.Sfx;
		ExternalGroup = SensoryAudioMixers.External;
		OccludedGroup = SensoryAudioMixers.Occluded;

		if (localSources != null) {
			for (int i = 0; i < localSources.Length; i++) {
				AssignMixer(localSources[i], SfxGroup);
			}
		}
		AssignMixer(remote3DSource, ExternalGroup ?? SfxGroup);
		_mixerAssigned = true;
	}

	/// <summary>
	/// Clears cached mixer group references on world unload so they re-resolve in the next world.
	/// </summary>
	public void ClearMixerState() {
		_mixerAssigned = false;
		SfxGroup = null;
		ExternalGroup = null;
		OccludedGroup = null;
		SensoryAudioMixers.Reset();
	}

	/// <summary>
	/// Returns the gender-matched dry cough clip pool with mutual fallback.
	/// </summary>
	public AudioClip[] GetCoughPool(bool isFemale) {
		AudioClip[] primary = isFemale ? CoughFemClips : CoughMascClips;
		AudioClip[] fallback = isFemale ? CoughMascClips : CoughFemClips;
		return primary != null && primary.Length > 0 ? primary : fallback;
	}

	/// <summary>
	/// Resolves the <see cref="AudioClip"/> matching a broadcast <see cref="SensoryCueKind"/> and variant index.
	/// </summary>
	public AudioClip ResolveRemoteClip(bool isFemale, SensoryCueKind cueKind, byte variant) => cueKind switch {
		SensoryCueKind.DryCough => PickVariant(GetCoughPool(isFemale), variant),
		SensoryCueKind.ColdShiver => ColdShiver,
		SensoryCueKind.BruteHit => PickVariant(BruteClips, variant),
		SensoryCueKind.BurnSizzle => PickVariant(BurnClips, variant),
		SensoryCueKind.DroidServo => DroidServo,
		_ => null
	};

	/// <summary>
	/// Destroys procedurally generated clips and clears all cached references.
	/// </summary>
	public void Dispose() {
		ClearMixerState();
		DestroyClip(GeigerClick);
		DestroyClip(TinnitusClip);
		DestroyClip(CommsRxBeep);
		DestroyClip(CommsTxPip);
		if (HeartbeatS1 != null && HeartbeatS1.name.StartsWith("SensoryKit_Proc_")) DestroyClip(HeartbeatS1);
		if (HeartbeatS2 != null && HeartbeatS2.name.StartsWith("SensoryKit_Proc_")) DestroyClip(HeartbeatS2);

		GeigerClick = null;
		TinnitusClip = null;
		CommsRxBeep = null;
		CommsTxPip = null;
		HeartbeatS1 = null;
		HeartbeatS2 = null;
		StomachRumble = null;
		ColdShiver = null;
		DroidServo = null;
		SuitColdBoot = null;
		CoughFemClips = null;
		CoughMascClips = null;
		BurnClips = null;
		BruteClips = null;
		_clipsLoaded = false;
	}

	/// <summary>
	/// Creates a non-spatial 2D <see cref="AudioSource"/> attached to <paramref name="host"/>.
	/// </summary>
	public static AudioSource Create2DSource(GameObject host, bool loop) {
		AudioSource src = host.AddComponent<AudioSource>();
		src.playOnAwake = false;
		src.loop = loop;
		src.spatialBlend = 0f;
		src.bypassReverbZones = true;
		src.volume = loop ? 0f : 1f;
		return src;
	}

	/// <summary>
	/// Plays a random clip from <paramref name="clips"/> on <paramref name="source"/> with pitch variation.
	/// </summary>
	public static bool PlayRandomPitched(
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
	/// Smoothly fades a looping <see cref="AudioSource"/> towards <paramref name="targetVol"/>,
	/// starting and stopping playback cleanly to avoid idle DSP cost.
	/// </summary>
	public static void UpdateLoopVolume(AudioSource src, float targetVol, float dt, float fadeSpeed) {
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
	/// Immediately stops a looping <see cref="AudioSource"/> and zeroes its volume.
	/// </summary>
	public static void StopLoop(AudioSource src) {
		if (src == null) return;
		if (src.isPlaying) src.Stop();
		src.volume = 0f;
	}

	/// <summary>
	/// Stops a one-shot <see cref="AudioSource"/> if it is currently playing.
	/// </summary>
	public static void StopIfPlaying(AudioSource src) {
		if (src != null && src.isPlaying) {
			src.Stop();
		}
	}

	/// <summary>Assigns <paramref name="clip"/> to <paramref name="src"/> when non-null.</summary>
	private static void AssignClip(AudioSource src, AudioClip clip) {
		if (src != null) src.clip = clip;
	}

	/// <summary>Assigns <paramref name="group"/> as the output mixer of <paramref name="source"/> when non-null.</summary>
	private static void AssignMixer(AudioSource source, AudioMixerGroup group) {
		if (source != null) source.outputAudioMixerGroup = group;
	}

	/// <summary>Triggers asynchronous/eager PCM decoding if <paramref name="clip"/> is currently unloaded.</summary>
	private static void PreloadClip(AudioClip clip) {
		if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) {
			clip.LoadAudioData();
		}
	}

	/// <summary>Preloads every clip in <paramref name="clips"/>.</summary>
	private static void PreloadClips(AudioClip[] clips) {
		if (clips == null) return;
		for (int i = 0; i < clips.Length; i++) {
			PreloadClip(clips[i]);
		}
	}

	/// <summary>Selects a clip variant from <paramref name="clips"/> using wrapped indexing.</summary>
	private static AudioClip PickVariant(AudioClip[] clips, byte variant) {
		if (clips == null || clips.Length == 0) return null;
		return clips[variant % clips.Length];
	}

	/// <summary>Compacts non-null clip references into a dense array without LINQ allocations.</summary>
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

	/// <summary>Destroys a procedurally created <see cref="AudioClip"/> if non-null.</summary>
	private static void DestroyClip(AudioClip clip) {
		if (clip != null) {
			Object.Destroy(clip);
		}
	}
}
