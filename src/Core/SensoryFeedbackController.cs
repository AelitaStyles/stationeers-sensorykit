// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using Stationeers.ModKit;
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
	private static readonly SingletonHost<SensoryFeedbackController> Host = new($"{SensoryHost.OwnerName}_SensoryHost");
	private static SensoryFeedbackController Instance => Host.Instance;

	private readonly SensoryStateTracker _tracker = new();
	private readonly SensoryAudioController _audio = new();
	private readonly SensoryVisualOverlay _visuals = new();
	private SensorySnapshot _lastSnapshot;
	private bool _wasYielded;

	/// <summary>Optional hook allowing a host mod (such as Mayday Medical) to project condition vitals onto <see cref="SensorySnapshot"/>.</summary>
	public delegate void SnapshotPostProcessorDelegate(Human human, ref SensorySnapshot snapshot);

	/// <summary>Optional snapshot post-processor invoked after sampling each frame.</summary>
	public static SnapshotPostProcessorDelegate SnapshotPostProcessor { get; set; }

	/// <summary>Most recent frame's smoothed physiological/robotic snapshot.</summary>
	public static SensorySnapshot CurrentSnapshot => Instance != null ? Instance._lastSnapshot : default;

	/// <summary>
	/// Creates the persistent sensory feedback host on non-headless builds.
	/// </summary>
	public static void EnsureInitialised() {
		if (GameManager.IsBatchMode) return;
		Host.GetOrCreate();
	}

	/// <summary>
	/// Triggers a brief walkie-talkie comms crackle if a suit voice alert plays during a solar storm
	/// or when suit/Droid battery is critically low.
	/// </summary>
	public static void NotifySuitVoiceAlertPlaying() {
		SensoryFeedbackController inst = Instance;
		if (GameManager.IsBatchMode || inst == null || SensoryHost.RefreshYieldIfNeeded() || !SensoryConfig.EffectiveSensoryAudio) {
			return;
		}

		if (ShouldTriggerVoiceAlertCrackle(inst._lastSnapshot)) {
			inst._audio.TriggerCommsCrackle(0.85f);
		}
	}

	/// <summary>Returns <c>true</c> when storm exposure, radiation, or critical battery warrants a radio crackle behind voice alerts.</summary>
	private static bool ShouldTriggerVoiceAlertCrackle(in SensorySnapshot snap) {
		if (snap.Valid) {
			return snap.SolarStormExposure > 0.15f || snap.Radiation > 0.35f || snap.SuitBatteryRatio < 0.15f;
		}
		Human human = InventoryManager.ParentHuman;
		if (!human.IsAlive()) return false;
		float storm = PlayerStateHelper.GetSolarStormExposure(human);
		float radDamage = human.DamageState != null ? human.DamageState.Radiation : 0f;
		float radLevel = SensoryCurves.ComputeRadiationTarget(
			isDead: human.IsDead,
			isRobot: human.SpeciesClass == CharacterCustomisation.SpeciesClass.Robot,
			stormEm: storm,
			radiationDamage: radDamage,
			radDelta: 0f
		);
		return storm > 0.15f
			|| radLevel > 0.35f
			|| PlayerStateHelper.GetPrimaryPowerRatio(human) < 0.15f;
	}

	/// <summary>
	/// Plays the VHF two-tone incoming message beep for remote chat or the subtle PTT release pip for local chat.
	/// </summary>
	public static void NotifyCommsTransmission(bool isLocal) {
		SensoryFeedbackController inst = Instance;
		if (GameManager.IsBatchMode || inst == null) return;

		Human human = InventoryManager.ParentHuman;
		bool enclosedRig = human.IsAlive() && (
			human.SpeciesClass == CharacterCustomisation.SpeciesClass.Robot
			|| PlayerStateHelper.GetClosedEvaHelmet(human) != null
			|| PlayerStateHelper.TryGetPoweredSensorLenses(human, out _)
		);
		inst._audio.PlayCommsRadioBeep(isLocal, enclosedRig);
	}

	/// <summary>
	/// Plays the cold-boot POST spin-up and beep cue when a worn suit or Droid powers up from empty.
	/// </summary>
	public static void NotifySuitColdBoot(bool isRobot) {
		SensoryFeedbackController inst = Instance;
		if (GameManager.IsBatchMode || inst == null) return;
		inst._audio.PlayColdBootAudio(isRobot);
	}

	/// <summary>
	/// Plays an external sensory audio cue from a remote multiplayer player in 3D space.
	/// </summary>
	public static void PlayRemoteCue(Human sourceHuman, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		SensoryFeedbackController inst = Instance;
		if (GameManager.IsBatchMode || SensoryHost.IsYielded || inst == null) return;
		inst._audio.PlayRemoteCue(sourceHuman, cueKind, variant, pitch, volume);
	}

	/// <summary>
	/// Resets tracked physiological state, stops looping audio, and hides overlays on world unload.
	/// </summary>
	public static void ClearSessionState() {
		SensoryAudioMessage.ClearSessionState();
		SensoryFeedbackController inst = Instance;
		if (inst == null) return;
		inst._tracker.Reset();
		inst._audio.ClearSessionState();
		inst._visuals.ClearSessionState();
		inst._lastSnapshot = default;
	}

	/// <summary>
	/// Releases procedural audio clips, textures, embedded audio pack, and destroys the host on plugin teardown.
	/// </summary>
	public static void Shutdown() {
		SnapshotPostProcessor = null;
		SensoryAudioMessage.ClearSessionState();
		SensoryFeedbackController inst = Instance;
		if (inst != null) {
			inst._audio.Dispose();
			inst._visuals.Dispose();
			Host.Destroy();
		}
		SensoryAudioBundle.Unload();
	}

	/// <summary>
	/// Initialises the sensory audio host on non-headless builds; the visual overlay is built lazily
	/// only when this copy of the kit is active and not yielded to a companion mod.
	/// </summary>
	private void Awake() {
		if (GameManager.IsBatchMode) return;
		_audio.Initialise(transform);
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
		if (HandleYieldState()) return;

		if (IsGameplaySuspended()) {
			TickIdle();
			return;
		}

		Human human = InventoryManager.ParentHuman;
		if (!human.IsAlive()) {
			TickIdle();
			return;
		}

		if (SensoryConfig.EffectiveSensoryVisuals) {
			_visuals.Initialise(transform);
		}

		float dt = Time.deltaTime;
		_lastSnapshot = _tracker.Sample(human, dt);
		SnapshotPostProcessor?.Invoke(human, ref _lastSnapshot);
		_audio.Tick(human, in _lastSnapshot, dt);
		_visuals.Tick(in _lastSnapshot, dt);
	}

	/// <summary>
	/// Checks whether a companion mod has claimed sensory ownership and tears down active state once on yield.
	/// </summary>
	private bool HandleYieldState() {
		if (!SensoryHost.RefreshYieldIfNeeded()) {
			_wasYielded = false;
			return false;
		}
		if (!_wasYielded) {
			_wasYielded = true;
			_tracker.Reset();
			_audio.ClearSessionState();
			_visuals.Dispose();
			_lastSnapshot = default;
		}
		return true;
	}

	/// <summary>
	/// Returns <c>true</c> when sensory feedback should stay idle (disabled, non-running state, paused, or tutorial).
	/// </summary>
	private static bool IsGameplaySuspended() {
		bool enabled = SensoryConfig.EffectiveSensoryAudio || SensoryConfig.EffectiveSensoryVisuals;
		return !enabled
			|| GameManager.GameState != GameState.Running
			|| WorldManager.IsGamePaused
			|| GameManager.IsTutorial
			|| GameManager.IsNewTutorial;
	}

	/// <summary>
	/// Clears the current snapshot, fades looping audio out, and hides active overlays while suspended.
	/// </summary>
	private void TickIdle() {
		_lastSnapshot = default;
		_audio.Tick(null, in _lastSnapshot, Time.unscaledDeltaTime);
		_visuals.ClearVisuals();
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
		Host.NotifyDestroyed(this);
	}
}
