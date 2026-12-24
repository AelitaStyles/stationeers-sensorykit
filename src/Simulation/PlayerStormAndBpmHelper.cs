// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Stationeers.ModKit;
using UnityEngine;
using Weather;

namespace Stationeers.SensoryKit;

/// <summary>
/// Evaluates outdoor storm exposure and samples physiological inputs for <see cref="CardiacBpmModel"/>.
/// Extracted from <see cref="PlayerStateHelper"/> to keep class coupling low.
/// </summary>
internal static class PlayerStormAndBpmHelper {
	/// <summary>
	/// Evaluates whether <paramref name="human"/> is exposed outdoors to an active weather event,
	/// scaling wind buffeting and solar EM interference by the worn suit's shielding.
	/// </summary>
	public static bool TryGetStormExposure(
		Human human,
		ISuit suit,
		out bool isSolarStorm,
		out float windIntensity,
		out float emIntensity
	) {
		isSolarStorm = false;
		windIntensity = 0f;
		emIntensity = 0f;

		if (!IsExposedToActiveWeather(human)) return false;

		ReadStormIntensities(out isSolarStorm, out windIntensity);
		ApplySuitStormShielding(suit, isSolarStorm, ref windIntensity, out emIntensity);
		return true;
	}

	/// <summary>Returns <c>true</c> when <paramref name="human"/> is outdoors in the active weather band.</summary>
	private static bool IsExposedToActiveWeather(Human human) {
		if (!human.IsAlive() || !WeatherManager.IsWeatherEventRunning) return false;
		if (!WeatherManager.CurrentEventAffects(human.transform.position.y)) return false;

		// Sealed rooms and non-global atmospheres shield the player from direct storm effects.
		if (human.Room != null) return false;
		return human.WorldAtmosphere == null || human.WorldAtmosphere.IsGlobalAtmosphere;
	}

	/// <summary>Reads raw solar-storm flag and normalised wind intensity from the active weather event.</summary>
	private static void ReadStormIntensities(out bool isSolarStorm, out float windIntensity) {
		isSolarStorm = false;
		windIntensity = 0f;

		WeatherEvent ev = WeatherManager.CurrentWeatherEvent;
		if (ev != null) {
			isSolarStorm = ev.SolarStormCameraEffect != null && ev.SolarStormCameraEffect.Value > 0.01f;
			windIntensity = ev.WindStrength != null ? Mathf.Clamp01(ev.WindStrength.Value / 2.5f) : 0f;
		}
		if (!isSolarStorm && windIntensity <= 0.01f) {
			windIntensity = 0.6f;
		}
	}

	/// <summary>Applies the worn suit's storm wind resistance and radiation shielding factors.</summary>
	private static void ApplySuitStormShielding(
		ISuit suit,
		bool isSolarStorm,
		ref float windIntensity,
		out float emIntensity
	) {
		if (suit is SuitBase suitBase) {
			if (suitBase.StormMovementSpeedMultiplier >= 0.95f) {
				windIntensity *= 0.25f;
			}
			emIntensity = isSolarStorm ? Mathf.Clamp(suitBase.RadiationFactor / 0.1f, 0.25f, 1f) : 0f;
			return;
		}
		emIntensity = isSolarStorm ? 1f : 0f;
	}

	/// <summary>
	/// Computes the canonical target organic heart rate (BPM) for <paramref name="human"/>.
	/// </summary>
	public static float ComputeOrganicTargetBpm(Human human, float speed, float acuteHitBoost) {
		if (!human.IsAlive() || human.SpeciesClass == SpeciesClass.Robot) return 0f;

		ISuit suit = human.Suit != null && human.Suit.AsThing.IsAlive() ? human.Suit : null;
		var inputs = BuildCoreInputs(human, suit, speed, acuteHitBoost);
		PopulateDamageInputs(human, ref inputs);
		PopulateStatusInputs(human, suit, ref inputs);
		return CardiacBpmModel.ComputeOrganicTargetBpm(in inputs);
	}

	/// <summary>Populates core species, motion, respiratory, hydration, and temperature fields for BPM calculation.</summary>
	private static OrganicBpmInputs BuildCoreInputs(Human human, ISuit suit, float speed, float acuteHitBoost) => new() {
		IsZrilian = human.SpeciesClass == SpeciesClass.Zrilian,
		IsDead = human.IsDead || human.State == EntityState.Dead,
		PeakOrganDamageRatio = PlayerStateHelper.GetPeakOrganDamageRatio(human),
		UnscaledTime = Time.unscaledTime,
		Speed = speed,
		Exertion = human.Exertion,
		Stress = human.Stress,
		GForce = human.GForce,
		AcuteHitBoost = acuteHitBoost,
		HydrationRatio = human.HydrationRatio,
		Breathlessness = human.Breathlessness,
		OxygenQuality = human.OxygenQuality,
		TemperatureC = ReadEnvironmentTemperatureC(human, suit)
	};

	/// <summary>Copies toxic, stun, and radiation damage points from <paramref name="human"/> into <paramref name="inputs"/>.</summary>
	private static void PopulateDamageInputs(Human human, ref OrganicBpmInputs inputs) {
		var dmg = human.DamageState;
		if (dmg == null) return;
		inputs.ToxicDamage = dmg.Toxic;
		inputs.StunDamage = dmg.Stun;
		inputs.RadiationDamage = dmg.Radiation;
	}

	/// <summary>Populates air-tank warning and local HUD <see cref="StatusUpdates"/> warning/critical flags.</summary>
	private static void PopulateStatusInputs(Human human, ISuit suit, ref OrganicBpmInputs inputs) {
		inputs.AirTankLow = IsAirTankLow(suit != null ? suit.AirTank : null);

		StatusUpdates su = ReferenceEquals(human, InventoryManager.ParentHuman) ? StatusUpdates.Instance : null;
		if (su == null) return;

		inputs.ToxinsWarning = PlayerStateHelper.IsStatusActive(su.ToxinsWarning);
		inputs.ToxinsCritical = PlayerStateHelper.IsStatusActive(su.ToxinsCritical);
		inputs.OxygenOrPressureWarning = PlayerStateHelper.IsStatusActive(su.OxygenWarning)
			|| PlayerStateHelper.IsStatusActive(su.PressureLowWarning);
		inputs.OxygenOrPressureCritical = PlayerStateHelper.IsStatusActive(su.OxygenCritical)
			|| PlayerStateHelper.IsStatusActive(su.PressureLowCritical);
		inputs.LeakWarning = PlayerStateHelper.IsStatusActive(su.LeakWarning);
		inputs.LeakCritical = PlayerStateHelper.IsStatusActive(su.LeakCritical);
		inputs.TemperatureHighWarning = PlayerStateHelper.IsStatusActive(su.TemperatureHighWarning);
		inputs.TemperatureHighCritical = PlayerStateHelper.IsStatusActive(su.TemperatureHighCritical);
		inputs.TemperatureLowWarning = PlayerStateHelper.IsStatusActive(su.TemperatureLowWarning);
		inputs.TemperatureLowCritical = PlayerStateHelper.IsStatusActive(su.TemperatureLowCritical);
	}

	/// <summary>Reads effective ambient or suit temperature in Celsius, defaulting to 20 °C in vacuum.</summary>
	private static float ReadEnvironmentTemperatureC(Human human, ISuit suit) {
		Atmosphere envAtmos = human.BreathingAtmosphere
			?? (suit != null ? suit.InternalAtmosphere : null)
			?? human.WorldAtmosphere;
		if (envAtmos == null || envAtmos.PressureGassesAndLiquids.ToFloat() <= 0.5f) {
			return 20f;
		}
		return envAtmos.Temperature.ToFloat() - 273.15f;
	}

	/// <summary>Returns <c>true</c> when the suit's air canister pressure has dropped below 1 MPa.</summary>
	private static bool IsAirTankLow(GasCanister airTank) =>
		airTank.IsAlive()
		&& airTank.InternalAtmosphere != null
		&& airTank.InternalAtmosphere.PressureGassesAndLiquids.ToFloat() < 1000f;
}
