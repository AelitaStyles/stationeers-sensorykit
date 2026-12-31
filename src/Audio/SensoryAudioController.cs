// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Entities;
using UnityEngine;
using Object = UnityEngine.Object;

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
internal sealed partial class SensoryAudioController : IDisposable {
	private static readonly int BreathOutJumpLandHash = Animator.StringToHash("BreathOut_JumpLand");
	private static readonly int FemaleBreathOutJumpLandHash = Animator.StringToHash("FemaleBreathOut_JumpLand");
	private static readonly int BreathOutLastBreathHash = Animator.StringToHash("BreathOutLastBreath");

	private const float MinSharedVocalGapSeconds = 9.5f;

	private readonly SensoryAudioResources _resources = new();
	private readonly SensoryRemoteCuePlayer _remotePlayer = new();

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
	private AudioSource[] _allLocalSources;
	private AudioSource[] _oneShotSources;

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
	private float _lastThirst;
	private float _lastHypothermia;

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

	/// <summary>Registers <paramref name="instance"/> as the active local controller for breath-patch callbacks.</summary>
	private static void SetActiveInstance(SensoryAudioController instance) => _activeInstance = instance;

	/// <summary>Clears the active controller reference if it still points to <paramref name="instance"/>.</summary>
	private static void ClearActiveInstanceIfMatches(SensoryAudioController instance) {
		if (ReferenceEquals(_activeInstance, instance)) {
			_activeInstance = null;
		}
	}

	/// <summary>Clears the vocal-tract breath suppression timestamp.</summary>
	private static void ResetBreathSuppression() => _suppressBreathUntil = 0f;

	/// <summary>
	/// Creates the audio host, 2D anatomical/hardware sources, and 3D remote source if not yet built.
	/// </summary>
	public void Initialise(Transform parent) {
		if (GameManager.IsBatchMode || _host != null) return;

		_host = new GameObject("SensoryKit_SensoryAudio");
		_host.transform.SetParent(parent, worldPositionStays: false);
		SetActiveInstance(this);

		_vocalSource = SensoryAudioResources.Create2DSource(_host, loop: false);
		_heartbeatSource = SensoryAudioResources.Create2DSource(_host, loop: false);
		_oneShot = SensoryAudioResources.Create2DSource(_host, loop: false);
		_pitchedOneShot = SensoryAudioResources.Create2DSource(_host, loop: false);
		_surfaceSource = SensoryAudioResources.Create2DSource(_host, loop: false);
		_bootSource = SensoryAudioResources.Create2DSource(_host, loop: false);
		_visorStaticLoop = SensoryAudioResources.Create2DSource(_host, loop: true);
		_commsStaticLoop = SensoryAudioResources.Create2DSource(_host, loop: true);
		_droidHumLoop = SensoryAudioResources.Create2DSource(_host, loop: true);
		_tinnitusLoop = SensoryAudioResources.Create2DSource(_host, loop: true);

		_oneShotSources = new[] { _vocalSource, _heartbeatSource, _oneShot, _pitchedOneShot, _surfaceSource, _bootSource };
		_allLocalSources = new[] {
			_vocalSource, _heartbeatSource, _oneShot, _pitchedOneShot, _surfaceSource, _bootSource,
			_visorStaticLoop, _commsStaticLoop, _droidHumLoop, _tinnitusLoop
		};

		_remotePlayer.Initialise(_host.transform);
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
		float masterVol = SensoryConfig.EffectiveSensoryAudioVolume;
		if (masterVol <= 0.001f) return;

		_resources.EnsureCommsClipsLoaded();
		_resources.EnsureMixerAssigned(_allLocalSources, _remotePlayer.Sources);
		AudioClip clip = isLocal ? _resources.CommsTxPip : _resources.CommsRxBeep;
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

		_resources.EnsureColdBootLoaded();
		_resources.EnsureMixerAssigned(_allLocalSources, _remotePlayer.Sources);
		if (_resources.SuitColdBoot == null) return;

		_bootSource.pitch = isRobot ? 0.94f : 1.0f;
		_bootSource.PlayOneShot(_resources.SuitColdBoot, 0.22f * masterVol);
	}

	/// <summary>
	/// Plays a broadcast external sensory cue at <paramref name="sourceHuman"/>'s world position in 3D space.
	/// </summary>
	public void PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume) =>
		_remotePlayer.PlayRemoteCue(sourceHuman, cueKind, variant, pitch, volume, _resources, EnsureAudioReady);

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

		EnsureAudioReady();
		float clampedDt = Mathf.Min(dt, 0.1f);
		AdvanceCooldowns(clampedDt);

		float calloutDuck = SensoryAudioAcoustics.IsSuitVoiceAlertSpeaking() ? 0.62f : 1.0f;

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

	/// <summary>Ensures clips are loaded/preloaded and mixer groups are bound to all audio sources.</summary>
	private void EnsureAudioReady() {
		_resources.EnsureClipsLoaded(_visorStaticLoop, _commsStaticLoop, _droidHumLoop, _tinnitusLoop);
		_resources.EnsureMixerAssigned(_allLocalSources, _remotePlayer.Sources);
	}

	/// <summary>Decrements per-channel refractory cooldowns by <paramref name="clampedDt"/>.</summary>
	private void AdvanceCooldowns(float clampedDt) {
		_sharedVocalCooldown = Mathf.Max(0f, _sharedVocalCooldown - clampedDt);
		_burnCooldown = Mathf.Max(0f, _burnCooldown - clampedDt);
		_bruteCooldown = Mathf.Max(0f, _bruteCooldown - clampedDt);
		_droidFaultCooldown = Mathf.Max(0f, _droidFaultCooldown - clampedDt);
		_commsCrackleTimer = Mathf.Max(0f, _commsCrackleTimer - clampedDt);
	}

	/// <summary>
	/// Stops all looping sources and resets airway/cooldown state on world unload.
	/// </summary>
	public void ClearSessionState() {
		SensoryAudioResources.StopLoop(_visorStaticLoop);
		SensoryAudioResources.StopLoop(_commsStaticLoop);
		SensoryAudioResources.StopLoop(_droidHumLoop);
		SensoryAudioResources.StopLoop(_tinnitusLoop);
		StopAllOneShotSources();
		_remotePlayer.Stop();

		_resources.ClearMixerState();
		ResetSessionTimers();
	}

	/// <summary>Stops every non-looping local audio source currently playing.</summary>
	private void StopAllOneShotSources() {
		if (_oneShotSources == null) return;
		for (int i = 0; i < _oneShotSources.Length; i++) {
			SensoryAudioResources.StopIfPlaying(_oneShotSources[i]);
		}
	}

	/// <summary>Resets all episodic timers, cooldowns, pending vocal reflexes, and tinnitus level.</summary>
	private void ResetSessionTimers() {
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
		_lastThirst = 0f;
		_lastHypothermia = 0f;
		ResetBreathSuppression();
	}

	/// <summary>Broadcasts an external sensory cue to multiplayer peers when the player's atmosphere carries sound.</summary>
	private static void BroadcastIfAudible(Human human, SensoryCueKind cueKind, byte variant, float pitch, float baseVolume) {
		if (human != null && SensoryAudioAcoustics.HasAudibleWorldAtmosphere(human)) {
			SensoryNetwork.SendAudio(human.ReferenceId, cueKind, variant, pitch, baseVolume);
		}
	}

	/// <summary>
	/// Releases procedural <see cref="AudioClip"/> instances and destroys the audio host on shutdown.
	/// </summary>
	public void Dispose() {
		ClearSessionState();
		_resources.Dispose();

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
		_allLocalSources = null;
		_oneShotSources = null;
		_remotePlayer.ClearReferences();
		ClearActiveInstanceIfMatches(this);
	}
}
