// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Persistent runtime coordinator for progressive 3-stage sensory health and damage feedback.
/// Orchestrates <see cref="SensoryStateTracker"/>, <see cref="SensoryAudioController"/>, and
/// <see cref="SensoryVisualOverlay"/> while respecting headless server mode, pause states,
/// and world teardown.
/// </summary>
[DefaultExecutionOrder(250)]
internal sealed class SensoryFeedbackController : MonoBehaviour {
	private static SensoryFeedbackController _instance;

	private readonly SensoryStateTracker _tracker = new();
	private readonly SensoryAudioController _audio = new();
	private readonly SensoryVisualOverlay _visuals = new();
	private SensorySnapshot _lastSnapshot;
	private bool _wasYielded;

	/// <summary>Most recent frame's smoothed physiological/robotic snapshot.</summary>
	public static SensorySnapshot CurrentSnapshot => _instance != null ? _instance._lastSnapshot : default;

	/// <summary>
	/// Creates the persistent sensory feedback host on non-headless builds.
	/// </summary>
	public static void EnsureInitialized() {
		if (GameManager.IsBatchMode || _instance != null) return;

		GameObject host = new($"{SensoryHost.OwnerName}_SensoryHost");
		DontDestroyOnLoad(host);
		_instance = host.AddComponent<SensoryFeedbackController>();
	}

	/// <summary>
	/// Triggers a brief walkie-talkie comms crackle if a suit voice alert plays during a solar storm
	/// or when suit/Droid battery is critically low.
	/// </summary>
	public static void NotifySuitVoiceAlertPlaying() {
		if (GameManager.IsBatchMode || _instance == null) return;
		if (SensoryHost.IsYielded || !SensoryConfig.EffectiveSensoryAudio) return;

		SensorySnapshot snap = _instance._lastSnapshot;
		if (!snap.Valid) return;

		if (snap.SolarStormExposure > 0.15f || snap.Radiation > 0.35f || snap.SuitBatteryRatio < 0.15f) {
			_instance._audio.TriggerCommsCrackle(0.85f);
		}
	}

	/// <summary>
	/// Plays the VHF two-tone incoming message beep for remote chat or the subtle PTT release pip for local chat.
	/// </summary>
	public static void NotifyCommsTransmission(bool isLocal) {
		if (GameManager.IsBatchMode || _instance == null) return;

		Human human = InventoryManager.ParentHuman;
		bool enclosedRig = human != null && (
			human.SpeciesClass == CharacterCustomisation.SpeciesClass.Robot
			|| PlayerStateHelper.GetClosedEvaHelmet(human) != null
			|| PlayerStateHelper.TryGetPoweredSensorLenses(human, out _)
		);
		_instance._audio.PlayCommsRadioBeep(isLocal, enclosedRig);
	}

	/// <summary>
	/// Plays the cold-boot POST spin-up and beep cue when a worn suit or Droid powers up from empty.
	/// </summary>
	public static void NotifySuitColdBoot(bool isRobot) {
		if (GameManager.IsBatchMode || _instance == null) return;
		_instance._audio.PlayColdBootAudio(isRobot);
	}

	/// <summary>
	/// Plays an external sensory audio cue from a remote multiplayer player in 3D space.
	/// </summary>
	public static void PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		if (GameManager.IsBatchMode || SensoryHost.IsYielded || _instance == null) return;
		_instance._audio.PlayRemoteCue(sourceHuman, cueKind, variant, pitch, volume);
	}

	/// <summary>
	/// Resets tracked physiological state, stops looping audio, and hides overlays on world unload.
	/// </summary>
	public static void ClearSessionState() {
		SensoryAudioMessage.ClearSessionState();
		if (_instance == null) return;
		_instance._tracker.Reset();
		_instance._audio.ClearSessionState();
		_instance._visuals.ClearSessionState();
		_instance._lastSnapshot = default;
	}

	/// <summary>
	/// Releases procedural audio clips, textures, AudioBundle, and destroys the host on plugin teardown.
	/// </summary>
	public static void Shutdown() {
		SensoryAudioMessage.ClearSessionState();
		if (_instance != null) {
			_instance._audio.Dispose();
			_instance._visuals.Dispose();
			Destroy(_instance.gameObject);
			_instance = null;
		}
		SensoryAudioBundle.Unload();
	}

	/// <summary>
	/// Initialises the sensory audio host on non-headless builds; the visual overlay is built lazily
	/// only when this copy of the kit is active and not yielded to a companion mod.
	/// </summary>
	private void Awake() {
		if (GameManager.IsBatchMode) return;
		_audio.Initialize(transform);
	}

	/// <summary>
	/// Re-evaluates the yield probe once all plugins have finished <c>Awake</c>.
	/// </summary>
	private void Start() {
		if (GameManager.IsBatchMode) return;
		SensoryHost.RefreshYieldIfNeeded();
		_wasYielded = SensoryHost.IsYielded;
	}

	/// <summary>
	/// Samples player state and drives sensory audio and overlay updates each frame.
	/// </summary>
	private void Update() {
		if (GameManager.IsBatchMode) return;

		if (SensoryHost.RefreshYieldIfNeeded()) {
			if (!_wasYielded) {
				_wasYielded = true;
				_tracker.Reset();
				_audio.ClearSessionState();
				_visuals.Dispose();
				_lastSnapshot = default;
			}
			return;
		}
		_wasYielded = false;

		bool enabled = SensoryConfig.EffectiveSensoryAudio || SensoryConfig.EffectiveSensoryVisuals;
		if (!enabled
			|| GameManager.GameState != GameState.Running
			|| WorldManager.IsGamePaused
			|| GameManager.IsTutorial
			|| GameManager.IsNewTutorial) {
			_lastSnapshot = default;
			_audio.Tick(null, in _lastSnapshot, Time.unscaledDeltaTime);
			_visuals.ClearVisuals();
			return;
		}

		Human human = InventoryManager.ParentHuman;
		if (human == null) {
			_lastSnapshot = default;
			_audio.Tick(null, in _lastSnapshot, Time.unscaledDeltaTime);
			_visuals.ClearVisuals();
			return;
		}

		if (SensoryConfig.EffectiveSensoryVisuals) {
			_visuals.Initialize(transform);
		}

		float dt = Time.deltaTime;
		_lastSnapshot = _tracker.Sample(human, dt);
		_audio.Tick(human, in _lastSnapshot, dt);
		_visuals.Tick(in _lastSnapshot, dt);
	}

	/// <summary>
	/// Applies camera post-processing and micro-motion after vanilla camera updates.
	/// </summary>
	private void LateUpdate() {
		if (GameManager.IsBatchMode || SensoryHost.IsYielded || !_lastSnapshot.Valid) return;
		_visuals.ApplyCameraLateUpdate(in _lastSnapshot);
	}

	/// <summary>
	/// Releases sensory audio and visual resources when the host object is destroyed.
	/// </summary>
	private void OnDestroy() {
		_audio.Dispose();
		_visuals.Dispose();
		if (ReferenceEquals(_instance, this)) {
			_instance = null;
		}
	}
}
