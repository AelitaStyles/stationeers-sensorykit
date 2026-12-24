// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using Stationeers.ModKit;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Per-frame snapshot of smoothed 3-stage physiological and robotic symptom severities (0..1),
/// discrete trauma spikes, and synchronised cardiac beat phase.
/// </summary>
internal struct SensorySnapshot {
	public bool Valid;
	public bool IsRobot;
	public bool IsZrilian;
	public bool IsFemale;
	public bool IsDead;
	public bool IsUnconscious;
	public bool HasClosedHelmet;
	public bool HasPoweredOptics;
	public bool HasPoweredSuit;
	public float SuitBatteryRatio;

	// Smoothed 0..1 progressive symptom severities (0..0.33 Stage 1, 0.33..0.67 Stage 2, 0.67..1.0 Stage 3)
	public float Hypoxia;
	public float Hypothermia;
	public float Hyperthermia;
	public float Radiation;
	public float SolarStormExposure;
	public float Toxins;
	public float Trauma;
	public float Hunger;
	public float Thirst;
	public float Exertion01;
	public float DroidPowerStrain;
	public float DroidHullDamage;
	public float DroidCellDamage;
	public float DroidHeatStrain;
	public float DroidCryoStrain;
	public float DroidSubmersion;
	public bool DroidOnCapacitor;
	public float StunRatio;

	// Discrete one-frame spikes
	public float BruteHitIntensity;
	public float BurnTickIntensity;
	public float StunSpikeIntensity;
	public float DroidFaultIntensity;
	public bool JustDied;

	// Live cardiac rhythm (synced with BPM & beat-pulsing tunnel)
	public float LiveBpm;
	public float BeatPulse01;
	public bool BeatS1Triggered;
	public bool BeatS2Triggered;

	// Optional client-side accessibility opt-out suppressions
	/// <summary>When <c>true</c>, suppresses local heartbeat thump audio.</summary>
	public bool SuppressHeartbeat { get; set; }
	/// <summary>When <c>true</c>, suppresses cough and shiver vocal distress cues.</summary>
	public bool SuppressVocalDistress { get; set; }
	/// <summary>When <c>true</c>, suppresses tunnel vignette and camera colour-grading overrides.</summary>
	public bool SuppressVignette { get; set; }
	/// <summary>When <c>true</c>, suppresses standing first-person flinch, shiver, and dizziness sway.</summary>
	public bool SuppressCameraMotion { get; set; }
	/// <summary>When <c>true</c>, suppresses visor static, ISO grain, and H-sync tear overlays.</summary>
	public bool SuppressHudStatic { get; set; }
}

/// <summary>
/// Tracks smooth 3-stage symptom progression with physiological recovery tails, discrete damage
/// spikes, and live cardiac phase for the local <see cref="Human"/>.
/// </summary>
internal sealed class SensoryStateTracker {
	private long _trackedEntityId = -1;
	private bool _hasPrevSample;
	private float _prevBrute;
	private float _prevBurn;
	private float _prevStun;
	private float _prevRadiation;
	private float _prevTotalDamage;
	private bool _prevDead;
	private long _gearSignature = long.MinValue;
	private float _prevGearBrute;
	private float _prevGearBurn;
	private float _gearBurnAccum;

	private float _hypoxia;
	private float _hypothermia;
	private float _hyperthermia;
	private float _radiation;
	private float _solarExposure;
	private float _toxins;
	private float _trauma;
	private float _acuteHitBoost;
	private float _burnAccum;
	private float _hunger;
	private float _thirst;
	private float _droidPower;
	private float _droidHull;
	private float _droidCell;
	private float _droidHeat;
	private float _droidCryo;
	private float _droidSubmersion;

	private float _liveBpm = 68.5f;
	private float _beatTimer;
	private bool _s2Pending;
	private float _s2Timer;
	private float _beatPulse;
	private bool _hasLastPos;
	private Vector3 _lastPos;
	private float _smoothedSpeed;

	/// <summary>
	/// Resets all tracked severities and previous-frame deltas on world teardown or entity switch.
	/// </summary>
	public void Reset() {
		_trackedEntityId = -1;
		_hasPrevSample = false;
		_prevBrute = 0f;
		_prevBurn = 0f;
		_prevStun = 0f;
		_prevRadiation = 0f;
		_prevTotalDamage = 0f;
		_prevDead = false;
		_gearSignature = long.MinValue;
		_prevGearBrute = 0f;
		_prevGearBurn = 0f;
		_gearBurnAccum = 0f;

		_hypoxia = 0f;
		_hypothermia = 0f;
		_hyperthermia = 0f;
		_radiation = 0f;
		_solarExposure = 0f;
		_toxins = 0f;
		_trauma = 0f;
		_acuteHitBoost = 0f;
		_burnAccum = 0f;
		_hunger = 0f;
		_thirst = 0f;
		_droidPower = 0f;
		_droidHull = 0f;
		_droidCell = 0f;
		_droidHeat = 0f;
		_droidCryo = 0f;
		_droidSubmersion = 0f;

		_liveBpm = 68.5f;
		_beatTimer = 0f;
		_s2Pending = false;
		_s2Timer = 0f;
		_beatPulse = 0f;
		_hasLastPos = false;
		_lastPos = Vector3.zero;
		_smoothedSpeed = 0f;
	}

	/// <summary>Raw per-frame damage channels read from the tracked character's <c>DamageState</c>.</summary>
	private struct DamageSample {
		/// <summary>Cumulative Brute damage points.</summary>
		public float Brute { get; set; }

		/// <summary>Cumulative Burn damage points.</summary>
		public float Burn { get; set; }

		/// <summary>Current Stun damage points.</summary>
		public float Stun { get; set; }

		/// <summary>Cumulative Radiation damage points.</summary>
		public float Radiation { get; set; }

		/// <summary>Cumulative Toxic damage points.</summary>
		public float Toxic { get; set; }

		/// <summary>Cumulative Oxygen-deprivation damage points.</summary>
		public float Oxygen { get; set; }

		/// <summary>Normalised total body damage ratio in [0, 1].</summary>
		public float TotalRatio { get; set; }

		/// <summary>Highest normalised damage ratio across body and critical subsystems.</summary>
		public float PeakSubsystemRatio { get; set; }
	}

	/// <summary>Discrete single-frame damage spike intensities and death transition flag.</summary>
	private struct DamageSpikes {
		/// <summary>Normalised single-frame Brute impact spike in [0, 1].</summary>
		public float Brute { get; set; }

		/// <summary>Normalised single-frame or accumulated Burn spike in [0, 1].</summary>
		public float Burn { get; set; }

		/// <summary>Normalised single-frame Stun shock spike in [0, 1].</summary>
		public float Stun { get; set; }

		/// <summary>Normalised single-frame Radiation delta in [0, 1].</summary>
		public float RadDelta { get; set; }

		/// <summary>Normalised single-frame Droid electrical fault spike in [0, 1].</summary>
		public float DroidFault { get; set; }

		/// <summary><c>true</c> on the exact frame the tracked character transitioned to dead.</summary>
		public bool JustDied { get; set; }
	}

	/// <summary>
	/// Evaluates the local player's physiological/robotic state and returns an updated <see cref="SensorySnapshot"/>.
	/// </summary>
	public SensorySnapshot Sample(Human human, float dt) {
		if (!human.IsAlive() || dt <= 0f) {
			return default;
		}

		EnsureTrackedEntity(human);
		float clampedDt = Mathf.Min(dt, 0.1f);
		UpdateSmoothedSpeed(human, dt, clampedDt);

		bool isRobot = human.SpeciesClass == SpeciesClass.Robot;
		bool isZrilian = human.SpeciesClass == SpeciesClass.Zrilian;
		bool isDead = human.State == EntityState.Dead || human.IsDead;
		bool hasClosedHelmet = PlayerStateHelper.GetClosedEvaHelmet(human) != null;
		float suitBat = PlayerStateHelper.GetPrimaryPowerRatio(human);

		DamageSample dmg = ReadDamageState(human, isRobot);
		DamageSpikes spikes = ComputeFrameSpikes(in dmg, isRobot, isDead, clampedDt);
		SampleGearDamage(human, clampedDt, out float gearBruteSpike, out float gearBurnSpike);

		float stormEm = PlayerStateHelper.GetSolarStormExposure(human);
		bool droidOnCapacitor = false;
		if (!isRobot) {
			UpdateOrganicSymptoms(human, in dmg, in spikes, isDead, isZrilian, hasClosedHelmet, stormEm, clampedDt);
		} else {
			UpdateDroidSymptoms(human, in dmg, in spikes, isDead, hasClosedHelmet, suitBat, stormEm, clampedDt, out droidOnCapacitor);
		}

		_solarExposure = SensoryCurves.SmoothSymptom(_solarExposure, stormEm, clampedDt, onsetRate: 0.75f, recoverRate: 0.45f);
		UpdateCardiacBeat(human, isRobot, isDead, isZrilian, clampedDt, out bool s1Trig, out bool s2Trig);

		return BuildSnapshot(
			human,
			in dmg,
			in spikes,
			hasClosedHelmet,
			suitBat,
			droidOnCapacitor,
			gearBruteSpike,
			gearBurnSpike,
			s1Trig,
			s2Trig
		);
	}

	/// <summary>Resets tracker baselines if the local player switched to a different <see cref="Human"/> entity.</summary>
	private void EnsureTrackedEntity(Human human) {
		if (human.ReferenceId == _trackedEntityId) return;
		Reset();
		_trackedEntityId = human.ReferenceId;
		_liveBpm = PlayerStateHelper.GetRestingBpm(human);
	}

	/// <summary>Updates exponentially smoothed locomotion speed in m/s, clamping spikes from teleports.</summary>
	private void UpdateSmoothedSpeed(Human human, float dt, float clampedDt) {
		Vector3 pos = human.transform.position;
		if (_hasLastPos && dt > 0.0001f) {
			float rawSpeed = Mathf.Min((pos - _lastPos).magnitude / dt, 20f);
			_smoothedSpeed = Mathf.Lerp(_smoothedSpeed, rawSpeed, 1f - Mathf.Exp(-10f * clampedDt));
		}
		_lastPos = pos;
		_hasLastPos = true;
	}

	/// <summary>Reads current damage channels and peak subsystem damage ratio from <paramref name="human"/>.</summary>
	private static DamageSample ReadDamageState(Human human, bool isRobot) {
		var dmg = human.DamageState;
		float totalRatio = dmg != null ? Mathf.Clamp01(dmg.TotalRatio) : 0f;
		return new DamageSample {
			Brute = dmg != null ? dmg.Brute : 0f,
			Burn = dmg != null ? dmg.Burn : 0f,
			Stun = dmg != null ? dmg.Stun : 0f,
			Radiation = dmg != null ? dmg.Radiation : 0f,
			Toxic = dmg != null ? dmg.Toxic : 0f,
			Oxygen = dmg != null ? dmg.Oxygen : 0f,
			TotalRatio = totalRatio,
			PeakSubsystemRatio = isRobot ? PlayerStateHelper.GetPeakOrganDamageRatio(human) : totalRatio
		};
	}

	/// <summary>Computes single-frame damage spikes from previous-frame baselines and updates stored baselines.</summary>
	private DamageSpikes ComputeFrameSpikes(in DamageSample dmg, bool isRobot, bool isDead, float clampedDt) {
		DamageSpikes spikes = default;
		if (_hasPrevSample) {
			float dBurn = dmg.Burn - _prevBurn;
			UpdateBurnAccumulator(dBurn, clampedDt);

			SensoryCurves.ComputeDamageSpikes(
				isRobot,
				dmg.Brute - _prevBrute,
				dBurn,
				dmg.Stun - _prevStun,
				dmg.Radiation - _prevRadiation,
				dmg.PeakSubsystemRatio - _prevTotalDamage,
				out float bruteSpike,
				out float burnSpike,
				out float stunSpike,
				out float radDelta,
				out float droidFault
			);

			burnSpike = ResolveAccumulatedBurnSpike(burnSpike);
			spikes = new DamageSpikes {
				Brute = bruteSpike,
				Burn = burnSpike,
				Stun = stunSpike,
				RadDelta = radDelta,
				DroidFault = droidFault,
				JustDied = isDead && !_prevDead
			};
		}

		_hasPrevSample = true;
		_prevBrute = dmg.Brute;
		_prevBurn = dmg.Burn;
		_prevStun = dmg.Stun;
		_prevRadiation = dmg.Radiation;
		_prevTotalDamage = dmg.PeakSubsystemRatio;
		_prevDead = isDead;
		return spikes;
	}

	/// <summary>Accumulates small per-frame burn increments so continuous heat damage still triggers sizzles.</summary>
	private void UpdateBurnAccumulator(float dBurn, float clampedDt) =>
		StepBurnAccumulator(ref _burnAccum, dBurn, clampedDt);

	private static void StepBurnAccumulator(ref float accum, float dBurn, float dt) {
		if (dBurn > 0.001f) {
			accum += dBurn;
		} else {
			accum = Mathf.MoveTowards(accum, 0f, dt * 0.5f);
		}
	}

	/// <summary>Promotes accumulated low-rate burn damage into a discrete burn spike once threshold is reached.</summary>
	private float ResolveAccumulatedBurnSpike(float burnSpike) {
		// Catch continuous low-per-frame burn ticks (e.g. lava or hot atmosphere) via rolling accumulator.
		if (burnSpike <= 0f && _burnAccum >= 0.35f) {
			float spike = Mathf.Clamp(_burnAccum / 5f, 0.35f, 1f);
			_burnAccum = 0f;
			return spike;
		}
		if (burnSpike > 0f) {
			_burnAccum = 0f;
			return Mathf.Max(burnSpike, 0.35f);
		}
		return burnSpike;
	}

	/// <summary>Evaluates and smooths all organic physiological symptom channels for the current frame.</summary>
	private void UpdateOrganicSymptoms(
		Human human,
		in DamageSample dmg,
		in DamageSpikes spikes,
		bool isDead,
		bool isZrilian,
		bool hasClosedHelmet,
		float stormEm,
		float clampedDt
	) {
		float lungRatio = human.OrganLungs.IsAlive() && human.OrganLungs.DamageState != null
			? human.OrganLungs.DamageState.TotalRatio
			: 0f;
		float targetHypoxia = SensoryCurves.ComputeHypoxiaTarget(isDead, human.OxygenQuality, lungRatio, dmg.Oxygen);

		PlayerStateHelper.TryGetEffectiveTemperatureC(human, hasClosedHelmet, out float tempC);
		SensoryCurves.ComputeThermalTargets(isDead, isZrilian, tempC, spikes.Burn, out float targetCold, out float targetHot);

		bool hasBreathAtmos = ReadBreathingToxinPressures(human, isZrilian, out float toxP, out float n2oP);
		float targetToxins = SensoryCurves.ComputeToxinsTarget(isDead, isZrilian, hasBreathAtmos, toxP, n2oP, dmg.Toxic);
		float targetRad = SensoryCurves.ComputeRadiationTarget(isDead, isRobot: false, stormEm, dmg.Radiation, spikes.RadDelta);

		UpdateAcuteHitBoost(spikes.Brute, spikes.Burn, clampedDt);
		float targetTrauma = SensoryCurves.ComputeTraumaTarget(isDead, dmg.TotalRatio, _acuteHitBoost);
		float targetHunger = SensoryCurves.ComputeNeedTarget(isDead, human.NutritionRatio);
		float targetThirst = SensoryCurves.ComputeNeedTarget(isDead, human.HydrationRatio);

		// Smooth with faster onset, slower physiological recovery tail
		_hypoxia = SensoryCurves.SmoothSymptom(_hypoxia, targetHypoxia, clampedDt, onsetRate: 0.45f, recoverRate: 0.14f);
		_hypothermia = SensoryCurves.SmoothSymptom(_hypothermia, targetCold, clampedDt, onsetRate: 0.25f, recoverRate: 0.10f);
		_hyperthermia = SensoryCurves.SmoothSymptom(_hyperthermia, targetHot, clampedDt, onsetRate: 0.35f, recoverRate: 0.12f);
		_toxins = SensoryCurves.SmoothSymptom(_toxins, targetToxins, clampedDt, onsetRate: 0.40f, recoverRate: 0.12f);
		_radiation = SensoryCurves.SmoothSymptom(_radiation, targetRad, clampedDt, onsetRate: 0.60f, recoverRate: 0.22f);
		_trauma = SensoryCurves.SmoothSymptom(_trauma, targetTrauma, clampedDt, onsetRate: 0.55f, recoverRate: 0.12f);
		_hunger = SensoryCurves.SmoothSymptom(_hunger, targetHunger, clampedDt, onsetRate: 0.30f, recoverRate: 0.35f);
		_thirst = SensoryCurves.SmoothSymptom(_thirst, targetThirst, clampedDt, onsetRate: 0.30f, recoverRate: 0.35f);
		ClearDroidSymptoms();
	}

	/// <summary>Reads species-specific toxin and N2O partial pressures from <paramref name="human"/>'s breathing gas.</summary>
	private static bool ReadBreathingToxinPressures(Human human, bool isZrilian, out float toxP, out float n2oP) {
		var atmos = human.BreathingAtmosphere;
		if (atmos == null) {
			toxP = 0f;
			n2oP = 0f;
			return false;
		}
		toxP = isZrilian
			? atmos.PartialPressureZrillianToxins.ToFloat()
			: atmos.PartialPressureHumanToxins.ToFloat();
		n2oP = atmos.PartialPressureNitrousOxide.ToFloat();
		return true;
	}

	/// <summary>Injects and decays the transient adrenaline/pain trauma boost following acute Brute or Burn hits.</summary>
	private void UpdateAcuteHitBoost(float bruteSpike, float burnSpike, float clampedDt) {
		if (bruteSpike > 0f || burnSpike > 0f) {
			_acuteHitBoost = Mathf.Max(_acuteHitBoost, Mathf.Max(bruteSpike, burnSpike) * 0.65f);
		}
		_acuteHitBoost = Mathf.MoveTowards(_acuteHitBoost, 0f, clampedDt * 0.08f);
	}

	/// <summary>Zeroes Droid-only symptom accumulators while tracking an organic player.</summary>
	private void ClearDroidSymptoms() {
		_droidPower = 0f;
		_droidHull = 0f;
		_droidCell = 0f;
		_droidHeat = 0f;
		_droidCryo = 0f;
		_droidSubmersion = 0f;
	}

	/// <summary>Evaluates and smooths all synthetic Droid strain channels for the current frame.</summary>
	private void UpdateDroidSymptoms(
		Human human,
		in DamageSample dmg,
		in DamageSpikes spikes,
		bool isDead,
		bool hasClosedHelmet,
		float suitBat,
		float stormEm,
		float clampedDt,
		out bool droidOnCapacitor
	) {
		droidOnCapacitor = !isDead && PlayerStateHelper.IsDroidOnReserveCapacitor(human);
		float targetPower = SensoryCurves.ComputeDroidPowerTarget(isDead, droidOnCapacitor, suitBat);
		float targetHull = SensoryCurves.ComputeDroidHullTarget(isDead, dmg.PeakSubsystemRatio);
		float targetCell = SensoryCurves.ComputeDroidCellTarget(isDead, PlayerStateHelper.GetDroidBatteryDamageRatio(human));
		float targetRad = SensoryCurves.ComputeRadiationTarget(isDead, isRobot: true, stormEm, dmg.Radiation, spikes.RadDelta);
		float targetSubmersion = isDead ? 0f : PlayerStateHelper.GetDroidLiquidSubmersion(human);

		float droidTempC = 20f;
		bool wearingSuit = human.Suit != null && human.Suit.AsThing.IsAlive();
		bool hasDroidTemp = !isDead && PlayerStateHelper.TryGetEffectiveTemperatureC(human, hasClosedHelmet && wearingSuit, out droidTempC);
		SensoryCurves.ComputeDroidThermalTargets(isDead, hasDroidTemp, droidTempC, spikes.Burn, out float targetHeat, out float targetCryo);

		_droidPower = SensoryCurves.SmoothSymptom(_droidPower, targetPower, clampedDt, onsetRate: 0.55f, recoverRate: 0.40f);
		_droidHull = SensoryCurves.SmoothSymptom(_droidHull, targetHull, clampedDt, onsetRate: 0.60f, recoverRate: 0.25f);
		_droidCell = SensoryCurves.SmoothSymptom(_droidCell, targetCell, clampedDt, onsetRate: 0.60f, recoverRate: 0.30f);
		_droidHeat = SensoryCurves.SmoothSymptom(_droidHeat, targetHeat, clampedDt, onsetRate: 0.30f, recoverRate: 0.16f);
		_droidCryo = SensoryCurves.SmoothSymptom(_droidCryo, targetCryo, clampedDt, onsetRate: 0.25f, recoverRate: 0.14f);
		_droidSubmersion = SensoryCurves.SmoothSymptom(_droidSubmersion, targetSubmersion, clampedDt, onsetRate: 1.40f, recoverRate: 0.45f);
		_radiation = SensoryCurves.SmoothSymptom(_radiation, targetRad, clampedDt, onsetRate: 0.70f, recoverRate: 0.30f);
		ClearOrganicSymptoms();
	}

	/// <summary>Zeroes organic-only symptom accumulators while tracking a Droid.</summary>
	private void ClearOrganicSymptoms() {
		_hypoxia = 0f;
		_hypothermia = 0f;
		_hyperthermia = 0f;
		_toxins = 0f;
		_trauma = 0f;
		_hunger = 0f;
		_thirst = 0f;
	}

	/// <summary>Steps live organic BPM and advances S1/S2 cardiac beat triggers and pulse envelope.</summary>
	private void UpdateCardiacBeat(
		Human human,
		bool isRobot,
		bool isDead,
		bool isZrilian,
		float clampedDt,
		out bool s1Trig,
		out bool s2Trig
	) {
		s1Trig = false;
		s2Trig = false;
		if (isRobot) {
			_liveBpm = 0f;
			_beatPulse = 0f;
			return;
		}

		bool flatline = isDead || PlayerStateHelper.GetPeakOrganDamageRatio(human) >= 0.999f;
		float targetBpm = flatline ? 0f : PlayerStateHelper.ComputeOrganicTargetBpm(human, _smoothedSpeed, _acuteHitBoost);
		_liveBpm = PlayerStateHelper.StepBpm(_liveBpm, targetBpm, clampedDt, flatline);

		if (flatline || _liveBpm <= 1f) {
			_beatTimer = 0f;
			_s2Pending = false;
			_beatPulse = 0f;
			return;
		}

		AdvanceBeatTimers(isZrilian, clampedDt, out s1Trig, out s2Trig);
	}

	/// <summary>Advances the S1 beat period and delayed S2 ("dub") timers for the current live BPM.</summary>
	private void AdvanceBeatTimers(bool isZrilian, float clampedDt, out bool s1Trig, out bool s2Trig) {
		s1Trig = false;
		s2Trig = false;
		SensoryCurves.ComputeBeatTiming(_liveBpm, isZrilian, out float period, out float s2Gap);

		_beatTimer += clampedDt;
		if (_beatTimer >= period) {
			_beatTimer -= period;
			s1Trig = true;
			_s2Pending = true;
			_s2Timer = s2Gap;
			_beatPulse = 1f;
		}

		if (_s2Pending) {
			_s2Timer -= clampedDt;
			if (_s2Timer <= 0f) {
				_s2Pending = false;
				s2Trig = true;
				_beatPulse = Mathf.Max(_beatPulse, 0.72f);
			}
		}

		_beatPulse = Mathf.MoveTowards(_beatPulse, 0f, clampedDt * 3.4f);
	}

	/// <summary>Assembles the per-frame <see cref="SensorySnapshot"/> consumed by audio and visuals.</summary>
	private SensorySnapshot BuildSnapshot(
		Human human,
		in DamageSample dmg,
		in DamageSpikes spikes,
		bool hasClosedHelmet,
		float suitBat,
		bool droidOnCapacitor,
		float gearBruteSpike,
		float gearBurnSpike,
		bool s1Trig,
		bool s2Trig
	) {
		bool isRobot = human.SpeciesClass == SpeciesClass.Robot;
		bool hasPoweredSuit = PlayerStateHelper.HasPoweredSuit(human);
		bool hasPoweredOptics = isRobot
			|| (hasClosedHelmet && hasPoweredSuit)
			|| PlayerStateHelper.TryGetPoweredSensorLenses(human, out _);

		return new SensorySnapshot {
			Valid = true,
			IsRobot = isRobot,
			IsZrilian = human.SpeciesClass == SpeciesClass.Zrilian,
			IsFemale = human.Gender == Gender.Female,
			IsDead = human.State == EntityState.Dead || human.IsDead,
			IsUnconscious = human.State == EntityState.Unconscious || human.Unconscious,
			HasClosedHelmet = hasClosedHelmet,
			HasPoweredOptics = hasPoweredOptics,
			HasPoweredSuit = hasPoweredSuit,
			SuitBatteryRatio = suitBat,
			Hypoxia = _hypoxia,
			Hypothermia = _hypothermia,
			Hyperthermia = _hyperthermia,
			Radiation = _radiation,
			SolarStormExposure = _solarExposure,
			Toxins = _toxins,
			Trauma = _trauma,
			Hunger = _hunger,
			Thirst = _thirst,
			Exertion01 = Mathf.InverseLerp(0.8f, 4.5f, _smoothedSpeed),
			DroidPowerStrain = _droidPower,
			DroidHullDamage = _droidHull,
			DroidCellDamage = _droidCell,
			DroidHeatStrain = _droidHeat,
			DroidCryoStrain = _droidCryo,
			DroidSubmersion = _droidSubmersion,
			DroidOnCapacitor = droidOnCapacitor,
			StunRatio = Mathf.Clamp01(dmg.Stun / 100f),
			BruteHitIntensity = Mathf.Max(spikes.Brute, gearBruteSpike),
			BurnTickIntensity = Mathf.Max(spikes.Burn, gearBurnSpike),
			StunSpikeIntensity = spikes.Stun,
			DroidFaultIntensity = spikes.DroidFault,
			JustDied = spikes.JustDied,
			LiveBpm = _liveBpm,
			BeatPulse01 = _beatPulse,
			BeatS1Triggered = s1Trig,
			BeatS2Triggered = s2Trig
		};
	}

	/// <summary>
	/// Tracks Brute and Burn damage landing on the worn suit and helmet, returning attenuated
	/// impact and scorch spike intensities. Re-baselines silently whenever the worn gear changes
	/// so equipping already-damaged gear never registers as a hit.
	/// </summary>
	private void SampleGearDamage(Human human, float dt, out float gearBruteSpike, out float gearBurnSpike) {
		gearBruteSpike = 0f;
		gearBurnSpike = 0f;

		Thing suitThing = human.Suit != null ? human.Suit.AsThing : null;
		Thing helmetThing = human.HeadAsSpaceHelmet;
		long signature = ComputeGearSignature(suitThing, helmetThing);

		float gearBrute = 0f;
		float gearBurn = 0f;
		AccumulateGearDamage(suitThing, ref gearBrute, ref gearBurn);
		AccumulateGearDamage(helmetThing, ref gearBrute, ref gearBurn);

		if (signature != _gearSignature) {
			_gearSignature = signature;
			_prevGearBrute = gearBrute;
			_prevGearBurn = gearBurn;
			_gearBurnAccum = 0f;
			return;
		}

		float dBrute = gearBrute - _prevGearBrute;
		float dBurn = gearBurn - _prevGearBurn;
		_prevGearBrute = gearBrute;
		_prevGearBurn = gearBurn;

		if (dBrute > 0.75f) {
			gearBruteSpike = Mathf.Clamp01(dBrute / 18f) * 0.65f;
		}
		gearBurnSpike = UpdateGearBurnSpike(dBurn, dt);
	}

	/// <summary>Computes a combined identity signature for the currently worn suit and helmet.</summary>
	private static long ComputeGearSignature(Thing suitThing, Thing helmetThing) {
		long suitId = suitThing.IsAlive() ? suitThing.ReferenceId : 0L;
		long helmetId = helmetThing.IsAlive() ? helmetThing.ReferenceId : 0L;
		return (suitId * 397L) ^ helmetId;
	}

	/// <summary>Adds Brute and Burn damage from a worn gear <see cref="Thing"/> into the running totals.</summary>
	private static void AccumulateGearDamage(Thing thing, ref float brute, ref float burn) {
		if (!thing.IsAlive() || thing.DamageState == null) return;
		brute += thing.DamageState.Brute;
		burn += thing.DamageState.Burn;
	}

	/// <summary>Accumulates small suit/helmet burn ticks and emits an attenuated scorch spike when due.</summary>
	private float UpdateGearBurnSpike(float dBurn, float dt) {
		StepBurnAccumulator(ref _gearBurnAccum, dBurn, dt);
		if (_gearBurnAccum < 0.35f) return 0f;

		float spike = Mathf.Clamp(_gearBurnAccum / 5f, 0.35f, 1f) * 0.55f;
		_gearBurnAccum = 0f;
		return spike;
	}
}
