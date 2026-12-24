// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Pure-data physiological inputs for <see cref="CardiacBpmModel.ComputeOrganicTargetBpm"/>.
/// </summary>
internal struct OrganicBpmInputs {
	/// <summary><c>true</c> for reptilian Zrilian physiology; <c>false</c> for Human.</summary>
	public bool IsZrilian { get; set; }
	/// <summary><c>true</c> when the character is dead.</summary>
	public bool IsDead { get; set; }
	/// <summary>Highest normalised organ damage ratio in [0, 1].</summary>
	public float PeakOrganDamageRatio { get; set; }
	/// <summary>Monotonic unscaled time in seconds for resting sinus rhythm modulation.</summary>
	public float UnscaledTime { get; set; }
	/// <summary>Current movement speed in m/s.</summary>
	public float Speed { get; set; }
	/// <summary>Sustained physical exertion level in [0, 1].</summary>
	public float Exertion { get; set; }
	/// <summary>Acute physiological or psychological stress in [0, 1].</summary>
	public float Stress { get; set; }
	/// <summary>Experienced acceleration load in standard g.</summary>
	public float GForce { get; set; }
	/// <summary>Transient adrenaline spike following an acute injury in [0, 1].</summary>
	public float AcuteHitBoost { get; set; }
	/// <summary>Current toxic damage value.</summary>
	public float ToxicDamage { get; set; }
	/// <summary>Current stun damage value.</summary>
	public float StunDamage { get; set; }
	/// <summary>Current radiation damage value.</summary>
	public float RadiationDamage { get; set; }
	/// <summary><c>true</c> when the inhaled atmosphere carries a toxin warning.</summary>
	public bool ToxinsWarning { get; set; }
	/// <summary><c>true</c> when the inhaled atmosphere carries a critical toxin alert.</summary>
	public bool ToxinsCritical { get; set; }
	/// <summary>Normalised hydration ratio in [0, 1].</summary>
	public float HydrationRatio { get; set; }
	/// <summary>Air-hunger breathlessness level in [0, 1].</summary>
	public float Breathlessness { get; set; }
	/// <summary>Normalised breathable oxygen quality in [0, 1].</summary>
	public float OxygenQuality { get; set; }
	/// <summary><c>true</c> when oxygen or pressure is at warning level.</summary>
	public bool OxygenOrPressureWarning { get; set; }
	/// <summary><c>true</c> when oxygen or pressure is at critical level.</summary>
	public bool OxygenOrPressureCritical { get; set; }
	/// <summary><c>true</c> when suit integrity shows a leak warning.</summary>
	public bool LeakWarning { get; set; }
	/// <summary><c>true</c> when suit integrity shows a critical leak.</summary>
	public bool LeakCritical { get; set; }
	/// <summary><c>true</c> when the suit air tank is critically low.</summary>
	public bool AirTankLow { get; set; }
	/// <summary>Ambient or suit internal temperature in degrees Celsius.</summary>
	public float TemperatureC { get; set; }
	/// <summary><c>true</c> when high-temperature warning is active.</summary>
	public bool TemperatureHighWarning { get; set; }
	/// <summary><c>true</c> when critical high-temperature alert is active.</summary>
	public bool TemperatureHighCritical { get; set; }
	/// <summary><c>true</c> when low-temperature warning is active.</summary>
	public bool TemperatureLowWarning { get; set; }
	/// <summary><c>true</c> when critical low-temperature alert is active.</summary>
	public bool TemperatureLowCritical { get; set; }

	/// <summary>
	/// Returns a calm, healthy baseline snapshot at 20 °C with full oxygen and hydration.
	/// </summary>
	public static OrganicBpmInputs CreateHealthyBaseline(bool isZrilian = false) => new() {
		IsZrilian = isZrilian,
		HydrationRatio = 1f,
		OxygenQuality = 1f,
		GForce = 1f,
		TemperatureC = 20f
	};
}

/// <summary>
/// Pure-maths canonical organic cardiac BPM model shared by the Visor ECG trace,
/// heartbeat audio, and beat-pulsing tunnel overlay.
/// </summary>
internal static class CardiacBpmModel {
	/// <summary>
	/// Returns the resting cardiac rate in BPM for an organic species.
	/// </summary>
	public static float GetRestingBpm(bool isZrilian) => isZrilian ? 48.0f : 68.5f;

	/// <summary>
	/// Computes the target organic heart rate (BPM) from physiological inputs.
	/// Incorporates species resting pulse, exertion, stress, G-load, trauma, hypoxia,
	/// suit leaks, dehydration, acute hits, and thermal response.
	/// </summary>
	public static float ComputeOrganicTargetBpm(in OrganicBpmInputs input) {
		if (input.IsDead || input.PeakOrganDamageRatio >= 0.999f) {
			return 0f;
		}

		bool zrilian = input.IsZrilian;
		float baseline = ComputeBaselinePulse(input.UnscaledTime, zrilian);
		float exertionAndStrain = ComputeExertionAndStrain(in input, zrilian);
		float pain = input.PeakOrganDamageRatio * (zrilian ? 52f : 62f) + Mathf.Clamp01(input.AcuteHitBoost) * 24f;
		float toxStun = ComputeToxicAndStunStrain(in input);
		float dehydration = input.HydrationRatio < 0.25f ? (1f - input.HydrationRatio / 0.25f) * 16f : 0f;
		float panicAdditive = ComputeBreathAndLeakPanic(in input);
		float thermalDelta = ComputeThermalResponse(in input, zrilian, out bool hypothermic);

		float rawTarget = baseline + exertionAndStrain + pain + toxStun + dehydration + panicAdditive + thermalDelta;
		return ClampTargetBpm(rawTarget, zrilian, hypothermic);
	}

	/// <summary>Computes the resting sinus-modulated baseline heart rate for the species.</summary>
	private static float ComputeBaselinePulse(float unscaledTime, bool zrilian) {
		// Reptilian Zrilians run a slower resting pulse (~48 BPM) with stronger thermal scaling.
		float restBase = GetRestingBpm(zrilian);
		float oscillationRate = zrilian ? 0.95f : 1.35f;
		return restBase + Mathf.Sin(unscaledTime * oscillationRate) * 1.6f;
	}

	/// <summary>Computes additive BPM elevation from movement speed, physical exertion, and G-load.</summary>
	private static float ComputeExertionAndStrain(in OrganicBpmInputs input, bool zrilian) {
		float speedScale = zrilian ? 30f : 34f;
		float speedExertion = Mathf.Clamp01(input.Speed / 6.5f) * speedScale;
		float exertion = Mathf.Max(speedExertion, Mathf.Clamp01(input.Exertion) * 28f);
		float gStrain = Mathf.Clamp01((input.GForce - 1.3f) / 2.7f) * 32f;
		return exertion + gStrain;
	}

	/// <summary>Computes additive BPM elevation from toxic, stun, and radiation damage or active toxin alerts.</summary>
	private static float ComputeToxicAndStunStrain(in OrganicBpmInputs input) {
		float toxStun = 0f;
		if (input.ToxicDamage > 0.5f) {
			toxStun += Mathf.Lerp(16f, 38f, Mathf.Clamp01(input.ToxicDamage / 60f));
		}
		if (input.StunDamage > 0.5f) {
			toxStun += Mathf.Lerp(14f, 32f, Mathf.Clamp01(input.StunDamage / 60f));
		}
		if (input.RadiationDamage > 0.5f) {
			toxStun += Mathf.Lerp(10f, 24f, Mathf.Clamp01(input.RadiationDamage / 60f));
		}

		if (input.ToxinsCritical) {
			return Mathf.Max(toxStun, 34f);
		}
		if (input.ToxinsWarning) {
			return Mathf.Max(toxStun, 18f);
		}
		return toxStun;
	}

	/// <summary>Computes additive BPM elevation from hypoxia, suit leaks, built-in stress, and low air tank.</summary>
	private static float ComputeBreathAndLeakPanic(in OrganicBpmInputs input) {
		float breathPanic = Mathf.Clamp01(input.Breathlessness) * 48f;
		if (input.OxygenQuality < 0.5f) {
			breathPanic = Mathf.Max(breathPanic, Mathf.Lerp(28f, 54f, 1f - Mathf.Clamp01(input.OxygenQuality / 0.5f)));
		}
		if (input.OxygenOrPressureCritical) {
			breathPanic = Mathf.Max(breathPanic, 56f);
		} else if (input.OxygenOrPressureWarning) {
			breathPanic = Mathf.Max(breathPanic, 32f);
		}

		float leakPanic = 0f;
		if (input.LeakCritical) {
			leakPanic = 44f;
		} else if (input.LeakWarning) {
			leakPanic = 26f;
		}

		float builtInStress = Mathf.Clamp01(input.Stress) * 36f;
		float airLowStress = input.AirTankLow ? 14f : 0f;
		return Mathf.Max(breathPanic, leakPanic) + builtInStress + airLowStress;
	}

	/// <summary>Computes species-specific thermal BPM delta (shivering, bradycardia, torpor, or heat tachycardia).</summary>
	private static float ComputeThermalResponse(in OrganicBpmInputs input, bool zrilian, out bool hypothermic) {
		// Humans shiver in mild cold then drop into bradycardia in severe cold;
		// Zrilians tolerate -20..+80 °C, entering ectothermic torpor below -2 °C and overdrive above 58 °C.
		hypothermic = false;
		if (TryComputeHeatDelta(in input, zrilian, out float heatDelta)) {
			return heatDelta;
		}
		return ComputeColdDelta(in input, zrilian, out hypothermic);
	}

	/// <summary>Evaluates hyperthermic BPM elevation if warning or critical heat thresholds are exceeded.</summary>
	private static bool TryComputeHeatDelta(in OrganicBpmInputs input, bool zrilian, out float delta) {
		float tempC = input.TemperatureC;
		float highCritThreshold = zrilian ? 78f : 65f;
		if (input.TemperatureHighCritical || tempC > highCritThreshold) {
			delta = ComputeHighCriticalThermalDelta(tempC, zrilian);
			return true;
		}

		float highWarnThreshold = zrilian ? 58f : 38f;
		if (input.TemperatureHighWarning || tempC > highWarnThreshold) {
			delta = zrilian ? 34f : 26f;
			return true;
		}

		delta = 0f;
		return false;
	}

	/// <summary>Evaluates cold BPM response (Human mild shivering vs bradycardia; Zrilian ectothermic torpor).</summary>
	private static float ComputeColdDelta(in OrganicBpmInputs input, bool zrilian, out bool hypothermic) {
		float tempC = input.TemperatureC;
		float lowCritThreshold = zrilian ? -16f : -10f;
		if (input.TemperatureLowCritical || tempC < lowCritThreshold) {
			hypothermic = true;
			return zrilian ? -28f : -24f;
		}

		float lowWarnThreshold = zrilian ? -2f : 8f;
		if (input.TemperatureLowWarning || tempC < lowWarnThreshold) {
			hypothermic = zrilian;
			return zrilian ? -14f : 14f;
		}

		hypothermic = false;
		return 0f;
	}

	/// <summary>Computes critical high-temperature BPM boost, scaling further in extreme > 120 °C heat.</summary>
	private static float ComputeHighCriticalThermalDelta(float tempC, bool zrilian) {
		if (tempC > 120f) {
			return zrilian ? 72f : 62f;
		}
		return zrilian ? 58f : 48f;
	}

	/// <summary>Clamps raw target BPM to physiological species bounds for normal vs hypothermic states.</summary>
	private static float ClampTargetBpm(float rawTarget, bool zrilian, bool hypothermic) {
		if (zrilian) {
			return hypothermic ? Mathf.Clamp(rawTarget, 18f, 118f) : Mathf.Clamp(rawTarget, 42f, 158f);
		}
		return hypothermic ? Mathf.Clamp(rawTarget, 42f, 135f) : Mathf.Clamp(rawTarget, 62f, 184f);
	}

	/// <summary>
	/// Advances <paramref name="currentBpm"/> towards <paramref name="targetBpm"/> using realistic
	/// asymmetric adrenaline onset vs recovery slew rates.
	/// </summary>
	public static float StepBpm(float currentBpm, float targetBpm, float dt, bool flatline) {
		if (dt <= 0f) return currentBpm;
		if (flatline) return Mathf.MoveTowards(currentBpm, targetBpm, dt * 120f);
		float slewRate = targetBpm > currentBpm ? 42f : 14f;
		return Mathf.MoveTowards(currentBpm, targetBpm, dt * slewRate);
	}
}
