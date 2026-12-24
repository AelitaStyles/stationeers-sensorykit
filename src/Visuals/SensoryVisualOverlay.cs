// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace Stationeers.SensoryKit;

/// <summary>
/// Resolves progressive physiological and robotic visual symptoms through five non-competing
/// physical channels:
/// <list type="number">
/// <item><description>Retinal perfusion / peripheral tunnel (<c>CameraVignette.intensity</c>)</description></item>
/// <item><description>Cone starvation / colour washout (<c>CameraColorControl.Saturation</c>)</description></item>
/// <item><description>Photophobia glare vs metabolic dimming (<c>Brightness</c> &amp; <c>Contrast</c>)</description></item>
/// <item><description>Corneal focus &amp; optical dispersion (<c>blur</c> &amp; <c>chromaticAberration</c>)</description></item>
/// <item><description>Discrete sensor / vitreous hits (Bayer CMOS hot-pixels, phosphenes, ISO grain, sync tears)</description></item>
/// </list>
/// </summary>
internal sealed class SensoryVisualOverlay : IDisposable {
	private const int GrainTexSize = 256;
	private const int MaxFlashPool = 8;
	private const int MaxSyncBands = 3;

	private static readonly Color[] SyncBandColors = {
		new(0.52f, 0.94f, 1.00f, 0f),
		new(0.95f, 0.98f, 1.00f, 0f),
		new(1.00f, 0.74f, 0.32f, 0f)
	};

	/// <summary>
	/// Pooled radiation CMOS hot-pixel or cosmic-ray retinal phosphene particle.
	/// </summary>
	private struct FlashParticle {
		public RawImage Image;
		public RectTransform Rect;
		public float Timer;
		public float Duration;
		public float MaxAlpha;
	}

	private readonly SensoryCameraEffects _camera = new();

	private GameObject _canvasRoot;
	private CanvasGroup _rootGroup;
	private RawImage _grainImage;
	private RawImage[] _syncBandImages;
	private RectTransform[] _syncBandRects;
	private FlashParticle[] _flashes;

	private Texture2D _grainTex;
	private Texture2D _whiteTex;

	// Transient physiological & sensor timers
	private float _flinchPitch;
	private float _flinchRoll;
	private float _concussionPulse;
	private float _droidFaultPulse;
	private float _dryEyeTimer = 12f;
	private float _dryEyeWavePhase;
	private float _coldTearTimer = 6f;
	private float _coldTearWavePhase;
	private float _shiverBurstTimer;
	private float _shiverCooldown = 5f;
	private float _flashSpawnTimer = 1.2f;
	private float _tearTimer;
	private float _tearDuration = 0.08f;
	private float _tearAlpha;
	private float _grainScrollTimer;

	/// <summary>
	/// Builds the non-raycasted ScreenSpaceOverlay canvas for discrete sensor/vitreous artefacts.
	/// </summary>
	public void Initialise(Transform parent) {
		if (GameManager.IsBatchMode || _canvasRoot != null) return;

		_grainTex = SensoryOverlayTextures.CreateIsoGrainTexture(GrainTexSize);
		_whiteTex = SensoryOverlayTextures.CreateSolidWhiteTexture();

		_canvasRoot = new GameObject("SensoryKit_SensoryVisualCanvas");
		_canvasRoot.transform.SetParent(parent, worldPositionStays: false);

		Canvas canvas = _canvasRoot.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		canvas.sortingOrder = -50; // Behind UIKit modals, tooltips, and pause menus

		_rootGroup = _canvasRoot.AddComponent<CanvasGroup>();
		_rootGroup.interactable = false;
		_rootGroup.blocksRaycasts = false;
		_rootGroup.alpha = 1f;

		_grainImage = CreateFullScreenLayer(_canvasRoot.transform, "IsoGrain", _grainTex, new Color(1f, 1f, 1f, 0f));
		InitialiseSyncBands();
		InitialiseFlashPool();
	}

	/// <summary>
	/// Builds the pooled horizontal-sync glitch band strips for Droid fault and brownout artefacts.
	/// </summary>
	private void InitialiseSyncBands() {
		_syncBandImages = new RawImage[MaxSyncBands];
		_syncBandRects = new RectTransform[MaxSyncBands];
		for (int i = 0; i < MaxSyncBands; i++) {
			GameObject bandGo = new($"HSyncBand_{i}", typeof(RectTransform), typeof(RawImage));
			bandGo.transform.SetParent(_canvasRoot.transform, worldPositionStays: false);
			RectTransform bandRt = bandGo.GetComponent<RectTransform>();
			bandRt.anchorMin = new Vector2(0f, 0.5f);
			bandRt.anchorMax = new Vector2(1f, 0.5f);
			bandRt.sizeDelta = new Vector2(0f, 1.5f);
			RawImage bandImg = bandGo.GetComponent<RawImage>();
			bandImg.texture = _whiteTex;
			bandImg.color = SyncBandColors[i];
			bandImg.raycastTarget = false;
			_syncBandRects[i] = bandRt;
			_syncBandImages[i] = bandImg;
		}
	}

	/// <summary>
	/// Builds the pooled flash particles used for Bayer CMOS radiation hits and retinal phosphenes.
	/// </summary>
	private void InitialiseFlashPool() {
		_flashes = new FlashParticle[MaxFlashPool];
		for (int i = 0; i < MaxFlashPool; i++) {
			GameObject fGo = new($"RadFlash_{i}", typeof(RectTransform), typeof(RawImage));
			fGo.transform.SetParent(_canvasRoot.transform, worldPositionStays: false);
			RectTransform rt = fGo.GetComponent<RectTransform>();
			rt.anchorMin = new Vector2(0.5f, 0.5f);
			rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = new Vector2(3f, 3f);
			RawImage img = fGo.GetComponent<RawImage>();
			img.texture = _whiteTex;
			img.color = new Color(0.85f, 0.93f, 1f, 0f);
			img.raycastTarget = false;
			_flashes[i] = new FlashParticle { Image = img, Rect = rt };
		}
	}

	/// <summary>
	/// Updates discrete sensor/vitreous canvas hits and transient concussion, dry-eye, flinch, and shiver timers.
	/// </summary>
	public void Tick(in SensorySnapshot snap, float dt) {
		if (GameManager.IsBatchMode || _canvasRoot == null) return;

		float intensity = SensoryConfig.EffectiveSensoryVisualIntensity;
		if (SensoryCameraEffects.ShouldSuppressVisuals(in snap, intensity)) {
			ClearVisuals();
			return;
		}

		float clampedDt = Mathf.Min(dt, 0.1f);
		_rootGroup.alpha = 1f;

		UpdateShockPulses(in snap, clampedDt);
		UpdatePeriodicTearWaves(in snap, clampedDt);
		UpdateIsoGrain(in snap, clampedDt, intensity);
		UpdateSyncGlitchBands(in snap, clampedDt, intensity);
		TickRadiationFlashes(in snap, clampedDt, intensity);
		UpdateCameraMotionTimers(in snap, clampedDt, intensity);
	}

	/// <summary>
	/// Applies camera post-processing overrides and standing first-person motion in <c>LateUpdate</c>.
	/// </summary>
	public void ApplyCameraLateUpdate(in SensorySnapshot snap) {
		var state = new SensoryCameraEffects.TransientState {
			FlinchPitch = _flinchPitch,
			FlinchRoll = _flinchRoll,
			ConcussionPulse = _concussionPulse,
			DroidFaultPulse = _droidFaultPulse,
			DryEyeWavePhase = _dryEyeWavePhase,
			ColdTearWavePhase = _coldTearWavePhase,
			ShiverBurstTimer = _shiverBurstTimer
		};
		_camera.ApplyLateUpdate(in snap, in state);
	}

	/// <summary>
	/// Updates and decays the transient organic concussion and Droid fault pulses from acute damage spikes.
	/// </summary>
	private void UpdateShockPulses(in SensorySnapshot snap, float clampedDt) {
		if (!snap.IsRobot) {
			float painShock = Mathf.Max(snap.BruteHitIntensity, snap.BurnTickIntensity * 0.48f);
			if (painShock > 0.06f) {
				_concussionPulse = Mathf.Clamp01(Mathf.Max(_concussionPulse, painShock));
			}
			_droidFaultPulse = 0f;
		} else {
			float faultSpike = Mathf.Max(
				Mathf.Max(snap.DroidFaultIntensity, snap.StunSpikeIntensity),
				Mathf.Max(snap.BruteHitIntensity * 0.85f, snap.BurnTickIntensity * 0.75f)
			);
			if (faultSpike > 0.05f) {
				_droidFaultPulse = Mathf.Clamp01(Mathf.Max(_droidFaultPulse, faultSpike));
			}
			_concussionPulse = 0f;
		}
		_concussionPulse = Mathf.MoveTowards(_concussionPulse, 0f, clampedDt * 1.85f);
		_droidFaultPulse = Mathf.MoveTowards(_droidFaultPulse, 0f, clampedDt * 2.60f);
	}

	/// <summary>
	/// Advances periodic dry-eye and cold-air lacrimation blur waves that clear smoothly like a blink.
	/// </summary>
	private void UpdatePeriodicTearWaves(in SensorySnapshot snap, float clampedDt) {
		// Dehydration tear-film dry-eye blur wave (< ~14% hydration; clears like a blink)
		StepPeriodicWave(
			active: !snap.IsRobot && !snap.IsUnconscious && snap.Thirst > 0.52f,
			severity: snap.Thirst,
			dt: clampedDt,
			waveDuration: 1.6f,
			maxCooldown: 22f,
			minCooldown: 11f,
			idleTimerCap: 10f,
			ref _dryEyeWavePhase,
			ref _dryEyeTimer
		);

		// Cold-air lacrimation (watery-eye tear swell when Human helmet is open in cold air; clears like a blink)
		StepPeriodicWave(
			active: !snap.IsRobot && !snap.IsZrilian && !snap.IsUnconscious && !snap.HasClosedHelmet && snap.Hypothermia > 0.22f,
			severity: snap.Hypothermia,
			dt: clampedDt,
			waveDuration: 2.4f,
			maxCooldown: 11f,
			minCooldown: 4.5f,
			idleTimerCap: 5f,
			ref _coldTearWavePhase,
			ref _coldTearTimer
		);
	}

	/// <summary>
	/// Updates the full-screen CMOS ISO grain alpha, thermal tint, and UV scroll offset.
	/// </summary>
	private void UpdateIsoGrain(in SensorySnapshot snap, float clampedDt, float intensity) {
		if (snap.SuppressHudStatic) {
			_grainImage.color = new Color(1f, 1f, 1f, 0f);
			return;
		}
		float grainDrive = ComputeIsoGrainDrive(in snap);
		float grainAlpha = Mathf.Clamp01(grainDrive * 0.16f * intensity);
		Color coolCmos = new(0.90f, 0.95f, 1.00f, grainAlpha);
		Color warmAmpGlow = new(1.00f, 0.78f, 0.74f, grainAlpha);
		_grainImage.color = snap.IsRobot ? Color.Lerp(coolCmos, warmAmpGlow, snap.DroidHeatStrain * 0.85f) : coolCmos;
		if (grainAlpha <= 0.005f) return;

		_grainScrollTimer += clampedDt;
		if (_grainScrollTimer >= 0.045f) {
			_grainScrollTimer = 0f;
			_grainImage.uvRect = new Rect(Random.value, Random.value, 3.5f, 2.0f);
		}
	}

	/// <summary>
	/// Computes normalised [0..1] ISO sensor noise drive from optics radiation or Droid power/thermal/hull strain.
	/// </summary>
	private static float ComputeIsoGrainDrive(in SensorySnapshot snap) {
		if (!snap.IsRobot) {
			return snap.HasPoweredOptics ? snap.Radiation * 0.35f : 0f;
		}
		return SensoryCameraEffects.SoftUnion(
			Mathf.Max(snap.DroidPowerStrain * 0.90f, snap.DroidHullDamage * 0.65f),
			Mathf.Max(Mathf.Max(snap.DroidHeatStrain * 0.88f, snap.DroidCellDamage * 0.55f), snap.StunRatio * 0.85f)
		);
	}

	/// <summary>
	/// Triggers and decays Droid horizontal-sync tear bands when flashes are enabled.
	/// </summary>
	private void UpdateSyncGlitchBands(in SensorySnapshot snap, float clampedDt, float intensity) {
		if (snap.SuppressHudStatic || !SensoryConfig.EffectiveSensoryRadiationFlashes) {
			_tearTimer = 0f;
			SetSyncBandsAlpha(0f);
			return;
		}

		if (snap.IsRobot && _syncBandRects != null) {
			TryTriggerSyncGlitch(in snap, clampedDt, intensity);
		}

		if (_tearTimer > 0f) {
			_tearTimer -= clampedDt;
			float decay = _tearDuration > 0f ? Mathf.Clamp01(_tearTimer / _tearDuration) : 0f;
			SetSyncBandsAlpha(_tearAlpha * decay);
		} else {
			SetSyncBandsAlpha(0f);
		}
	}

	/// <summary>
	/// Probabilistically starts a new Droid H-sync glitch burst on fault spikes or sustained instability.
	/// </summary>
	private void TryTriggerSyncGlitch(in SensorySnapshot snap, float clampedDt, float intensity) {
		float continuousInstability = ComputeDroidSyncInstability(in snap);
		bool shouldTrigger = snap.DroidFaultIntensity > 0.12f
			|| (continuousInstability > 0.05f && Random.value < clampedDt * continuousInstability);
		if (!shouldTrigger) return;

		_tearDuration = Random.Range(0.045f, 0.115f);
		_tearTimer = _tearDuration;
		float strength = Mathf.Max(snap.DroidFaultIntensity, Mathf.Clamp01(continuousInstability * 0.55f));
		_tearAlpha = Mathf.Clamp01(strength * 0.30f * intensity);
		RandomiseSyncBandLayout();
	}

	/// <summary>
	/// Computes continuous Droid display-sync instability from hull damage, stun, capacitor reserve, or submersion.
	/// </summary>
	private static float ComputeDroidSyncInstability(in SensorySnapshot snap) {
		float hull = snap.DroidHullDamage > 0.38f ? snap.DroidHullDamage * 1.4f : 0f;
		float stun = snap.StunRatio > 0.30f ? snap.StunRatio * 2.2f : 0f;
		float cap = snap.DroidOnCapacitor ? 2.4f : 0f;
		float sub = snap.DroidSubmersion > 0.25f ? snap.DroidSubmersion * 1.5f : 0f;
		return Mathf.Max(Mathf.Max(hull, stun), Mathf.Max(cap, sub));
	}

	/// <summary>
	/// Randomises the vertical band positions, horizontal spans, and thickness of the H-sync glitch strips.
	/// </summary>
	private void RandomiseSyncBandLayout() {
		float baseY = Random.Range(0.14f, 0.86f);
		for (int i = 0; i < MaxSyncBands; i++) {
			float y = Mathf.Clamp(baseY + (i - 1) * Random.Range(0.008f, 0.026f), 0.06f, 0.94f);
			float xMin = Random.value < 0.35f ? Random.Range(0.0f, 0.28f) : 0f;
			float xMax = Random.value < 0.35f ? Random.Range(0.72f, 1.0f) : 1f;
			_syncBandRects[i].anchorMin = new Vector2(xMin, y);
			_syncBandRects[i].anchorMax = new Vector2(xMax, y);
			_syncBandRects[i].sizeDelta = new Vector2(0f, Random.Range(1.0f, 2.8f));
		}
	}

	/// <summary>
	/// Updates impact flinch offsets and cold-shiver burst timers when standing first-person motion is permitted.
	/// </summary>
	private void UpdateCameraMotionTimers(in SensorySnapshot snap, float clampedDt, float intensity) {
		if (!SensoryConfig.EffectiveSensoryMotionEffects || snap.IsUnconscious || !SensoryCameraEffects.CanApplyCameraMotion()) {
			_flinchPitch = 0f;
			_flinchRoll = 0f;
			_shiverBurstTimer = 0f;
			return;
		}

		UpdateFlinchOffsets(in snap, clampedDt, intensity);
		UpdateShiverBurst(in snap, clampedDt);
	}

	/// <summary>
	/// Injects and exponentially damps pitch/roll flinch jolts from acute Brute or Burn hits.
	/// </summary>
	private void UpdateFlinchOffsets(in SensorySnapshot snap, float clampedDt, float intensity) {
		float hit = Mathf.Max(snap.BruteHitIntensity, snap.BurnTickIntensity * 0.65f);
		if (hit > 0.05f) {
			float joltScale = snap.IsRobot ? 0.72f : 1.0f;
			float rollSign = Random.value < 0.5f ? -1f : 1f;
			_flinchPitch += Random.Range(0.6f, 1.35f) * hit * joltScale * intensity;
			_flinchRoll += rollSign * Random.Range(0.5f, 1.25f) * hit * joltScale * intensity;
		}
		float damp = Mathf.Exp(-clampedDt * (snap.IsRobot ? 22.0f : 9.0f));
		_flinchPitch *= damp;
		_flinchRoll *= damp;
	}

	/// <summary>
	/// Schedules intermittent hypothermic shiver tremor bursts for Humans.
	/// </summary>
	private void UpdateShiverBurst(in SensorySnapshot snap, float clampedDt) {
		if (snap.IsRobot || snap.IsZrilian || snap.Hypothermia <= 0.32f) {
			_shiverBurstTimer = 0f;
			return;
		}
		if (_shiverBurstTimer > 0f) {
			_shiverBurstTimer -= clampedDt;
			return;
		}
		_shiverCooldown -= clampedDt;
		if (_shiverCooldown <= 0f) {
			_shiverBurstTimer = Random.Range(0.45f, 0.95f);
			_shiverCooldown = Mathf.Lerp(9.0f, 3.2f, snap.Hypothermia) * Random.Range(0.75f, 1.25f);
		}
	}

	/// <summary>
	/// Restores camera overrides, hides overlays, and forgets captured post-process baselines on world teardown
	/// so the next world captures fresh baselines from its own <see cref="CameraController"/>.
	/// </summary>
	public void ClearSessionState() {
		ClearVisuals();
		_dryEyeTimer = 12f;
		_coldTearTimer = 6f;
		_shiverCooldown = 5f;
		_flashSpawnTimer = 1.2f;
		_tearDuration = 0.08f;
		_tearAlpha = 0f;
		_grainScrollTimer = 0f;
		_camera.ClearBaselines();
	}

	/// <summary>
	/// Immediately hides all discrete overlay elements, restores camera post-process overrides,
	/// and resets transient timers.
	/// </summary>
	public void ClearVisuals() {
		_camera.RestoreOverrides();
		if (_rootGroup != null) _rootGroup.alpha = 0f;
		_flinchPitch = 0f;
		_flinchRoll = 0f;
		_concussionPulse = 0f;
		_droidFaultPulse = 0f;
		_dryEyeWavePhase = 0f;
		_coldTearWavePhase = 0f;
		_shiverBurstTimer = 0f;
		_tearTimer = 0f;
		SetSyncBandsAlpha(0f);
		ClearFlashPool();
	}

	/// <summary>
	/// Zeroes every pooled flash particle timer and hides its <see cref="RawImage"/>.
	/// </summary>
	private void ClearFlashPool() {
		if (_flashes == null) return;
		for (int i = 0; i < _flashes.Length; i++) {
			_flashes[i].Timer = 0f;
			if (_flashes[i].Image != null) {
				Color c = _flashes[i].Image.color;
				c.a = 0f;
				_flashes[i].Image.color = c;
			}
		}
	}

	/// <summary>
	/// Destroys generated textures, restores camera overrides, and destroys the overlay canvas on shutdown.
	/// </summary>
	public void Dispose() {
		_camera.RestoreOverrides();
		if (_canvasRoot != null) {
			Object.Destroy(_canvasRoot);
			_canvasRoot = null;
		}
		if (_grainTex != null) { Object.Destroy(_grainTex); _grainTex = null; }
		if (_whiteTex != null) { Object.Destroy(_whiteTex); _whiteTex = null; }
		_rootGroup = null;
		_grainImage = null;
		_syncBandImages = null;
		_syncBandRects = null;
		_flashes = null;
		_camera.ClearBaselines();
	}

	/// <summary>
	/// Advances a periodic optical wave (dry-eye blur or cold-air lacrimation) that triggers on a
	/// severity-scaled interval and clears smoothly like a blink.
	/// </summary>
	private static void StepPeriodicWave(
		bool active,
		float severity,
		float dt,
		float waveDuration,
		float maxCooldown,
		float minCooldown,
		float idleTimerCap,
		ref float wavePhase,
		ref float timer
	) {
		if (!active) {
			wavePhase = Mathf.MoveTowards(wavePhase, 0f, dt * 2f);
			timer = Mathf.Min(timer, idleTimerCap);
			return;
		}
		if (wavePhase > 0f) {
			wavePhase = Mathf.MoveTowards(wavePhase, 0f, dt / waveDuration);
			return;
		}
		timer -= dt;
		if (timer <= 0f) {
			wavePhase = 1f;
			timer = Mathf.Lerp(maxCooldown, minCooldown, severity) * Random.Range(0.8f, 1.2f);
		}
	}

	/// <summary>
	/// Updates the alpha of all horizontal-sync glitch bands, giving the centre band slightly higher weight.
	/// </summary>
	private void SetSyncBandsAlpha(float alpha) {
		if (_syncBandImages == null) return;
		for (int i = 0; i < _syncBandImages.Length; i++) {
			if (_syncBandImages[i] == null) continue;
			Color c = SyncBandColors[i];
			float bandWeight = i == 1 ? 1.0f : 0.72f;
			c.a = alpha > 0f ? alpha * bandWeight : 0f;
			_syncBandImages[i].color = c;
		}
	}

	/// <summary>
	/// Spawns and animates Bayer CMOS radiation hot-pixels/streaks (optics/Droid) or rare
	/// blue-white cosmic-ray retinal phosphenes (naked organic eyes).
	/// </summary>
	private void TickRadiationFlashes(in SensorySnapshot snap, float dt, float intensity) {
		if (_flashes == null) return;

		bool opticCmos = snap.HasPoweredOptics || snap.IsRobot;
		if (ShouldSpawnRadiationFlash(in snap, opticCmos)) {
			StepRadiationFlashSpawn(in snap, opticCmos, dt, intensity);
		}
		FadeActiveFlashes(dt);
	}

	private static bool ShouldSpawnRadiationFlash(in SensorySnapshot snap, bool opticCmos) =>
		SensoryConfig.EffectiveSensoryRadiationFlashes
		&& snap.Radiation > 0.08f
		&& !(opticCmos && snap.SuppressHudStatic);

	private void StepRadiationFlashSpawn(in SensorySnapshot snap, bool opticCmos, float dt, float intensity) {
		_flashSpawnTimer -= dt;
		if (_flashSpawnTimer > 0f) return;

		float rate = opticCmos
			? Mathf.Lerp(1.2f, 15f, snap.Radiation * snap.Radiation)
			: Mathf.Lerp(0.18f, 1.4f, snap.Radiation);
		_flashSpawnTimer = Mathf.Max(0.045f, (1f / rate) * Random.Range(0.5f, 1.6f));
		SpawnFlash(opticCmos, snap.Radiation, intensity);
	}

	private void FadeActiveFlashes(float dt) {
		for (int i = 0; i < _flashes.Length; i++) {
			ref FlashParticle p = ref _flashes[i];
			if (p.Timer <= 0f) continue;
			p.Timer -= dt;
			float u = p.Duration > 0f ? Mathf.Clamp01(p.Timer / p.Duration) : 0f;
			Color c = p.Image.color;
			c.a = u * p.MaxAlpha;
			p.Image.color = c;
		}
	}

	/// <summary>
	/// Activates a pooled flash particle as either a Bayer CMOS hot-pixel/readout streak or a retinal phosphene.
	/// </summary>
	private void SpawnFlash(bool opticCmos, float radSeverity, float intensity) {
		int freeIndex = FindFreeFlashIndex();
		if (freeIndex < 0) return;

		ref FlashParticle p = ref _flashes[freeIndex];
		Vector2 anchor = PickOffCentreAnchor();
		p.Rect.anchorMin = anchor;
		p.Rect.anchorMax = anchor;
		p.Rect.anchoredPosition = Vector2.zero;

		if (opticCmos) {
			ConfigureOpticCmosFlash(ref p, radSeverity, intensity);
		} else {
			ConfigurePhospheneFlash(ref p, radSeverity, intensity);
		}
		p.Timer = p.Duration;
	}

	/// <summary>
	/// Finds an inactive slot in <see cref="_flashes"/>, or returns -1 when the pool is full.
	/// </summary>
	private int FindFreeFlashIndex() {
		for (int i = 0; i < _flashes.Length; i++) {
			if (_flashes[i].Timer <= 0f) return i;
		}
		return -1;
	}

	/// <summary>
	/// Picks a normalised viewport anchor outside the central crosshair region.
	/// </summary>
	private static Vector2 PickOffCentreAnchor() {
		// Keep flashes clear of the dead-centre crosshair
		float ax = Random.Range(0.05f, 0.95f);
		float ay = Random.Range(0.05f, 0.95f);
		if (Mathf.Abs(ax - 0.5f) < 0.14f && Mathf.Abs(ay - 0.5f) < 0.14f) {
			ax = ax < 0.5f ? 0.22f : 0.78f;
		}
		return new Vector2(ax, ay);
	}

	/// <summary>
	/// Configures a flash particle as a sharp Bayer CMOS hot-pixel or horizontal readout streak.
	/// </summary>
	private static void ConfigureOpticCmosFlash(ref FlashParticle p, float radSeverity, float intensity) {
		bool isStreak = radSeverity > 0.45f && Random.value < 0.28f;
		p.Rect.sizeDelta = isStreak
			? new Vector2(Random.Range(18f, 68f), 1.2f)
			: new Vector2(Random.Range(1.5f, 3.2f), Random.Range(1.5f, 3.2f));
		p.Rect.localRotation = Quaternion.identity;
		p.Duration = Random.Range(0.035f, 0.095f);
		p.MaxAlpha = Mathf.Clamp01(Mathf.Lerp(0.32f, 0.72f, radSeverity) * intensity);
		p.Image.color = PickBayerHitColor(isStreak, p.MaxAlpha);
	}

	/// <summary>
	/// Selects a realistic Bayer R/G/B photosite colour or saturated white for a CMOS radiation hit.
	/// </summary>
	private static Color PickBayerHitColor(bool isStreak, float alpha) {
		// Real Bayer-array CMOS radiation strikes occasionally saturate a single R/G/B photosite
		if (isStreak) return new Color(0.96f, 0.98f, 1.0f, alpha);
		float roll = Random.value;
		if (roll < 0.12f) return new Color(1.0f, 0.28f, 0.22f, alpha);
		if (roll < 0.26f) return new Color(0.30f, 1.0f, 0.42f, alpha);
		if (roll < 0.34f) return new Color(0.35f, 0.62f, 1.0f, alpha);
		return new Color(0.96f, 0.98f, 1.0f, alpha);
	}

	/// <summary>
	/// Configures a flash particle as a faint blue-white cosmic-ray retinal phosphene streak.
	/// </summary>
	private static void ConfigurePhospheneFlash(ref FlashParticle p, float radSeverity, float intensity) {
		// Subtle blue-white cosmic-ray retinal phosphene pinprick/micro-streak
		p.Rect.sizeDelta = new Vector2(Random.Range(4f, 14f), 1.8f);
		p.Rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 180f));
		p.Duration = Random.Range(0.08f, 0.16f);
		p.MaxAlpha = Mathf.Clamp01(Mathf.Lerp(0.14f, 0.34f, radSeverity) * intensity);
		p.Image.color = new Color(0.72f, 0.86f, 1.0f, p.MaxAlpha);
	}

	/// <summary>
	/// Creates a stretched, non-raycasted full-screen <see cref="RawImage"/> layer.
	/// </summary>
	private static RawImage CreateFullScreenLayer(Transform parent, string name, Texture2D tex, Color color) {
		GameObject go = new(name, typeof(RectTransform), typeof(RawImage));
		go.transform.SetParent(parent, worldPositionStays: false);
		RectTransform rt = go.GetComponent<RectTransform>();
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
		RawImage img = go.GetComponent<RawImage>();
		img.texture = tex;
		img.color = color;
		img.raycastTarget = false;
		return img;
	}
}

/// <summary>
/// Procedural texture generators for <see cref="SensoryVisualOverlay"/>.
/// </summary>
internal static class SensoryOverlayTextures {
	/// <summary>
	/// Generates a tileable monochrome high-ISO sensor grain texture for Droid undervoltage/damage.
	/// </summary>
	public static Texture2D CreateIsoGrainTexture(int size) {
		Texture2D tex = new(size, size, TextureFormat.RGBA32, mipChain: false) {
			name = "SensoryKit_SensoryIsoGrain",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Point
		};
		Color32[] px = new Color32[size * size];
		System.Random rng = new(9001);
		for (int i = 0; i < px.Length; i++) {
			byte v = (byte)rng.Next(40, 255);
			byte a = (byte)(rng.Next(0, 100) < 35 ? rng.Next(80, 220) : 0);
			px[i] = new Color32(v, v, v, a);
		}
		tex.SetPixels32(px);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}

	/// <summary>
	/// Generates a 1×1 solid white texture for procedural streaks and phosphenes.
	/// </summary>
	public static Texture2D CreateSolidWhiteTexture() {
		Texture2D tex = new(1, 1, TextureFormat.RGBA32, mipChain: false) { name = "SensoryKit_SensoryWhite" };
		tex.SetPixel(0, 0, Color.white);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return tex;
	}
}
