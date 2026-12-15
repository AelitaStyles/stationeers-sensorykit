// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using CharacterCustomisation;
using UnityEngine;
using UnityEngine.Audio;

namespace Stationeers.SensoryKit;

/// <summary>
/// Arbitrates progressive sensory audio across four non-competing anatomical/hardware channels:
/// <list type="number">
/// <item><description>Single Vocal Tract / Airway (strictly 1 sound at a time: breath, cough, shiver, impact grunt, last breath)</description></item>
/// <item><description>Internal Visceral / Bone-Conducted (BPM heartbeat, stomach rumble, opt-in tinnitus)</description></item>
/// <item><description>Physical Surface Contact (blunt body thud, burn sizzle)</description></item>
/// <item><description>Suit / Optics / Droid Electronics (Geiger clicks, CRT/comms static, Droid hum/servo/faults)</description></item>
/// </list>
/// Also models source-to-listener atmospheric pressure, vacuum gaps, helmet visor muffling, and wall/room
/// occlusion for 3D multiplayer cues.
/// </summary>
internal sealed partial class SensoryAudioController {
	private static readonly int BreathOutJumpLandHash = Animator.StringToHash("BreathOut_JumpLand");
	private static readonly int FemaleBreathOutJumpLandHash = Animator.StringToHash("FemaleBreathOut_JumpLand");
	private static readonly int BreathOutLastBreathHash = Animator.StringToHash("BreathOutLastBreath");

	private const float RemoteMaxAudibleRange = 18f;
	private const float RemoteMaxAudibleRangeSq = RemoteMaxAudibleRange * RemoteMaxAudibleRange;
	private const float FullAtmosPressureKpa = 3.0f;
	private const float VacuumCutoffKpa = 0.20f;
	private const float MinSharedVocalGapSeconds = 9.5f;

	private GameObject _host;
	private AudioSource _vocalSource;
	private AudioSource _heartbeatSource;
	private AudioSource _oneShot;
	private AudioSource _pitchedOneShot;
	private AudioSource _surfaceSource;
	private AudioSource _bootSource;
	private AudioSource _visorStaticLoop;
	private AudioSource _commsStaticLoop;
	private AudioSource _droidHumLoop;
	private AudioSource _tinnitusLoop;
	private GameObject _remote3DHost;
	private AudioSource _remote3DSource;

	private AudioMixerGroup _sfxGroup;
	private AudioMixerGroup _externalGroup;
	private AudioMixerGroup _occludedGroup;

	// Cached clips (bundle + procedural fallbacks)
	private AudioClip _hbS1;
	private AudioClip _hbS2;
	private AudioClip _stomachRumble;
	private AudioClip _coldShiver;
	private AudioClip[] _coughFemClips;
	private AudioClip[] _coughMascClips;
	private AudioClip[] _burnClips;
	private AudioClip[] _bruteClips;
	private AudioClip _droidServo;
	private AudioClip _suitColdBoot;
	private AudioClip _geigerClick;
	private AudioClip _tinnitusClip;
	private AudioClip _commsRxBeep;
	private AudioClip _commsTxPip;

	private bool _clipsLoaded;
	private bool _mixerAssigned;
	private float _hungerTimer = 18f;
	private float _thirstTimer = 22f;
	private float _coldTimer = 10f;
	private float _sharedVocalCooldown;
	private bool _lastVocalWasCough;
	private float _burnCooldown;
	private float _bruteCooldown;
	private float _droidServoTimer = 14f;
	private float _droidFaultCooldown;
	private float _geigerTimer = 0.2f;
	private float _tinnitusLevel;
	private float _commsCrackleTimer;
	private float _submersionCrackleTimer = 4f;
	private bool _pendingCough;
	private bool _pendingShiver;
	private float _pendingCoughVol;
	private float _pendingShiverVol;
	private bool _pendingIsFemale;
	private float _pendingMasterVol;

	private static SensoryAudioController _activeInstance;
	private static float _suppressBreathUntil;

	/// <summary>
	/// Returns <c>true</c> while a Channel 1 vocal cue (cough, shiver, winded impact grunt, or dying breath)
	/// or its post-cue recovery gap owns the airway so vanilla <c>Human.PlayBreathAudio</c> waits cleanly.
	/// </summary>
	internal static bool ShouldHoldBreathAudio => Time.unscaledTime < _suppressBreathUntil;

	/// <summary>
	/// Invoked from <c>Human.PlayBreathAudio</c> when a vanilla breath clip finishes, handing the airway
	/// to any queued cough or shiver reflex once an exhale cycle has completed.
	/// </summary>
	internal static bool TryConsumePendingVocalCue(Human human) {
		if (_activeInstance == null || human == null) return false;
		return _activeInstance.TryFirePendingVocalCue(human);
	}

	/// <summary>
	/// Creates the audio host, 2D anatomical/hardware sources, and 3D remote source if not yet built.
	/// </summary>
	public void Initialize(Transform parent) {
		if (GameManager.IsBatchMode || _host != null) return;

		_host = new GameObject("SensoryKit_SensoryAudio");
		_host.transform.SetParent(parent, worldPositionStays: false);
		_activeInstance = this;

		_vocalSource = Create2DSource(_host, loop: false);
		_heartbeatSource = Create2DSource(_host, loop: false);
		_oneShot = Create2DSource(_host, loop: false);
		_pitchedOneShot = Create2DSource(_host, loop: false);
		_surfaceSource = Create2DSource(_host, loop: false);
		_bootSource = Create2DSource(_host, loop: false);
		_visorStaticLoop = Create2DSource(_host, loop: true);
		_commsStaticLoop = Create2DSource(_host, loop: true);
		_droidHumLoop = Create2DSource(_host, loop: true);
		_tinnitusLoop = Create2DSource(_host, loop: true);

		_remote3DHost = new GameObject("SensoryKit_SensoryRemote3DAudio");
		_remote3DHost.transform.SetParent(_host.transform, worldPositionStays: false);
		_remote3DSource = _remote3DHost.AddComponent<AudioSource>();
		_remote3DSource.playOnAwake = false;
		_remote3DSource.loop = false;
		_remote3DSource.spatialBlend = 1f;
		_remote3DSource.minDistance = 1.2f;
		_remote3DSource.maxDistance = RemoteMaxAudibleRange;
		_remote3DSource.rolloffMode = AudioRolloffMode.Logarithmic;
	}

	/// <summary>
	/// Triggers a brief walkie-talkie comms crackle burst (e.g. behind a suit AI voice alert
	/// during a solar storm, liquid short, or low battery).
	/// </summary>
	public void TriggerCommsCrackle(float durationSeconds = 0.85f) {
		if (GameManager.IsBatchMode || !SensoryConfig.EffectiveSensoryAudio) return;
		_commsCrackleTimer = Mathf.Max(_commsCrackleTimer, durationSeconds);
	}

	/// <summary>
	/// Plays a crisp VHF two-tone incoming message beep (or subtle Quindar PTT release pip for outgoing local chat).
	/// </summary>
	public void PlayCommsRadioBeep(bool isLocal, bool enclosedRig) {
		if (GameManager.IsBatchMode || _host == null || _oneShot == null) return;
		float masterVol = SensoryConfig.SensoryAudioVolume != null
			? Mathf.Clamp01(SensoryConfig.SensoryAudioVolume.Value)
			: 0.85f;
		if (masterVol <= 0.001f) return;

		EnsureClipsLoaded();
		EnsureMixerAssigned();

		AudioClip clip = isLocal ? _commsTxPip : _commsRxBeep;
		if (clip == null) return;

		float baseGain = isLocal ? 0.16f : 0.28f;
		if (!enclosedRig) {
			baseGain *= 0.78f;
		}
		_oneShot.PlayOneShot(clip, baseGain * masterVol);
	}

	/// <summary>
	/// Plays the vintage POST spin-up and beep audio when a worn suit or Droid powers up from empty.
	/// </summary>
	public void PlayColdBootAudio(bool isRobot) {
		if (GameManager.IsBatchMode || _host == null || _bootSource == null) return;
		float masterVol = SensoryConfig.EffectiveSensoryAudioVolume;
		if (masterVol <= 0.001f) return;

		EnsureClipsLoaded();
		EnsureMixerAssigned();
		if (_suitColdBoot == null) return;

		_bootSource.pitch = isRobot ? 0.94f : 1.0f;
		_bootSource.PlayOneShot(_suitColdBoot, 0.22f * masterVol);
	}

	/// <summary>
	/// Updates all four audio channels for the current frame.
	/// </summary>
	public void Tick(Human human, in SensorySnapshot snap, float dt) {
		if (GameManager.IsBatchMode || _host == null) return;

		float masterVol = SensoryConfig.EffectiveSensoryAudioVolume;
		if (!snap.Valid || masterVol <= 0.001f || WorldManager.IsGamePaused) {
			SilenceLoops(dt);
			return;
		}

		EnsureClipsLoaded();
		EnsureMixerAssigned();
		float clampedDt = Mathf.Min(dt, 0.1f);

		_sharedVocalCooldown = Mathf.Max(0f, _sharedVocalCooldown - clampedDt);
		_burnCooldown = Mathf.Max(0f, _burnCooldown - clampedDt);
		_bruteCooldown = Mathf.Max(0f, _bruteCooldown - clampedDt);
		_droidFaultCooldown = Mathf.Max(0f, _droidFaultCooldown - clampedDt);
		_commsCrackleTimer = Mathf.Max(0f, _commsCrackleTimer - clampedDt);

		bool voiceAlertSpeaking = StatusUpdates.Instance != null
			&& StatusUpdates.Instance.Audio != null
			&& StatusUpdates.Instance.Audio.isPlaying;
		float calloutDuck = voiceAlertSpeaking ? 0.62f : 1.0f;

		if (!snap.IsRobot) {
			SyncVocalMixerToBreathChannel(human);
			TickOrganicAudio(human, in snap, clampedDt, masterVol);
		} else {
			_pendingCough = false;
			_pendingShiver = false;
			TickDroidAudio(human, in snap, clampedDt, masterVol, calloutDuck);
		}

		TickRadiationAndStaticAudio(in snap, clampedDt, masterVol, calloutDuck);
		TickTinnitusAudio(in snap, clampedDt, masterVol);
	}

	/// <summary>
	/// Stops all looping sources and resets airway/cooldown state on world unload.
	/// </summary>
	public void ClearSessionState() {
		StopLoop(_visorStaticLoop);
		StopLoop(_commsStaticLoop);
		StopLoop(_droidHumLoop);
		StopLoop(_tinnitusLoop);
		if (_vocalSource != null && _vocalSource.isPlaying) _vocalSource.Stop();
		if (_heartbeatSource != null && _heartbeatSource.isPlaying) _heartbeatSource.Stop();
		if (_oneShot != null && _oneShot.isPlaying) _oneShot.Stop();
		if (_pitchedOneShot != null && _pitchedOneShot.isPlaying) _pitchedOneShot.Stop();
		if (_surfaceSource != null && _surfaceSource.isPlaying) _surfaceSource.Stop();
		if (_bootSource != null && _bootSource.isPlaying) _bootSource.Stop();
		if (_remote3DSource != null && _remote3DSource.isPlaying) _remote3DSource.Stop();

		_mixerAssigned = false;
		_sfxGroup = null;
		_externalGroup = null;
		_occludedGroup = null;
		SensoryAudioMixers.Reset();
		_hungerTimer = 18f;
		_thirstTimer = 22f;
		_coldTimer = 10f;
		_sharedVocalCooldown = 0f;
		_lastVocalWasCough = false;
		_burnCooldown = 0f;
		_bruteCooldown = 0f;
		_droidServoTimer = 14f;
		_droidFaultCooldown = 0f;
		_geigerTimer = 0.2f;
		_tinnitusLevel = 0f;
		_commsCrackleTimer = 0f;
		_submersionCrackleTimer = 4f;
		_pendingCough = false;
		_pendingShiver = false;
		_suppressBreathUntil = 0f;
	}

	/// <summary>
	/// Releases procedural <see cref="AudioClip"/> instances and destroys the audio host on shutdown.
	/// </summary>
	public void Dispose() {
		ClearSessionState();
		DestroyProceduralClip(ref _geigerClick);
		DestroyProceduralClip(ref _tinnitusClip);
		DestroyProceduralClip(ref _commsRxBeep);
		DestroyProceduralClip(ref _commsTxPip);
		if (_hbS1 != null && _hbS1.name.StartsWith("SensoryKit_Proc_")) DestroyProceduralClip(ref _hbS1);
		if (_hbS2 != null && _hbS2.name.StartsWith("SensoryKit_Proc_")) DestroyProceduralClip(ref _hbS2);
		_hbS1 = null;
		_hbS2 = null;
		_stomachRumble = null;
		_coldShiver = null;
		_droidServo = null;
		_suitColdBoot = null;
		_coughFemClips = null;
		_coughMascClips = null;
		_burnClips = null;
		_bruteClips = null;

		if (_host != null) {
			Object.Destroy(_host);
			_host = null;
		}
		_vocalSource = null;
		_heartbeatSource = null;
		_oneShot = null;
		_pitchedOneShot = null;
		_surfaceSource = null;
		_bootSource = null;
		_visorStaticLoop = null;
		_commsStaticLoop = null;
		_droidHumLoop = null;
		_tinnitusLoop = null;
		_remote3DHost = null;
		_remote3DSource = null;
		_sfxGroup = null;
		_externalGroup = null;
		_occludedGroup = null;
		if (ReferenceEquals(_activeInstance, this)) {
			_activeInstance = null;
		}
		_clipsLoaded = false;
		_mixerAssigned = false;
	}
}
