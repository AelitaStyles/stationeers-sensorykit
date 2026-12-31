// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Clothing;
using Assets.Scripts.Objects.Clothing.Suits;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.UI;
using CharacterCustomisation;
using Objects.Items;
using Stationeers.ModKit;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Shared queries for the local player's helmet, suit, optics, atmosphere, and storm exposure.
/// </summary>
internal static class PlayerStateHelper {
	private static readonly int EmergencyEvaSuitHash = Animator.StringToHash("ItemEmergencyEvaSuit");

	/// <summary>
	/// Returns <c>true</c> if <paramref name="suit"/> is the disposable Emergency EVA Suit
	/// (matched by both runtime type and <c>ItemEmergencyEvaSuit</c> prefab hash).
	/// </summary>
	public static bool IsEmergencySuit(ISuit suit) =>
		suit != null && suit.AsThing.IsAlive() && (suit is EmergencySuit || suit.AsThing.PrefabHash == EmergencyEvaSuitHash);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="mask"/> is a sealed EVA visor helmet rather than a filter mask.
	/// </summary>
	public static bool IsEvaVisorHelmet(GasMask mask) => mask.IsAlive() && mask is not FilterMask;

	/// <summary>
	/// Returns the worn closed EVA visor helmet, or <c>null</c> if open, absent, or a filter mask.
	/// </summary>
	public static GasMask GetClosedEvaHelmet(Human human) {
		if (!human.IsAlive()) return null;
		GasMask helmet = human.HeadAsSpaceHelmet.IsAlive()
			? human.HeadAsSpaceHelmet
			: human.HelmetSlot?.Get<GasMask>();
		return IsEvaVisorHelmet(helmet) && !helmet.IsOpen ? helmet : null;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="cell"/> is live and holds remaining charge.
	/// On multiplayer clients, <see cref="BatteryCell.PowerStored"/> is not synced (always 0),
	/// so client checks fall back to the networked <see cref="BatteryCell.IsEmpty"/> and
	/// <see cref="BatteryCell.CurrentPowerPercentage"/> properties.
	/// </summary>
	public static bool HasBatteryCharge(BatteryCell cell) {
		if (!cell.IsAlive()) return false;
		if (GameManager.RunSimulation) {
			return !cell.IsEmpty && cell.PowerStored > 0f;
		}
		return !cell.IsEmpty || cell.CurrentPowerPercentage > 0;
	}

	/// <summary>
	/// Returns the normalised charge ratio [0, 1] of <paramref name="cell"/>, or 0 if null or destroyed.
	/// Uses <see cref="BatteryCell.PowerRatio"/> when running the simulation (single-player/host) and falls back
	/// to the networked <see cref="BatteryCell.CurrentPowerPercentage"/> on multiplayer clients.
	/// </summary>
	public static float GetBatteryChargeRatio(BatteryCell cell) {
		if (!cell.IsAlive()) return 0f;
		if (GameManager.RunSimulation) {
			return Mathf.Clamp01(cell.PowerRatio);
		}
		if (cell.CurrentPowerPercentage > 0) {
			return Mathf.Clamp01(cell.CurrentPowerPercentage / 100f);
		}
		return cell.IsEmpty ? 0f : 0.005f;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="suit"/> is live and has remaining battery charge.
	/// </summary>
	public static bool IsSuitPowered(ISuit suit) =>
		suit != null && suit.AsThing.IsAlive() && HasBatteryCharge(suit.Battery);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="human"/> is a powered Droid or wearing a powered EVA suit.
	/// </summary>
	public static bool HasPoweredSuit(Human human) {
		if (!human.IsAlive()) return false;
		if (human.SpeciesClass == SpeciesClass.Robot) {
			return HasBatteryCharge(human.RobotBattery);
		}
		return IsSuitPowered(human.Suit);
	}

	/// <summary>
	/// Returns <c>true</c> if the local player is a powered Droid or wearing a powered EVA suit.
	/// </summary>
	public static bool HasPoweredSuit() => HasPoweredSuit(InventoryManager.ParentHuman);

	/// <summary>
	/// Returns <c>true</c> if <paramref name="human"/> is wearing powered, switched-on <see cref="SensorLenses"/>.
	/// </summary>
	public static bool TryGetPoweredSensorLenses(Human human, out SensorLenses lenses) {
		lenses = human.IsAlive() ? human.GlassesSlot?.Get<SensorLenses>() : null;
		if (!lenses.IsAlive() || !lenses.OnOff || !lenses.Powered || !HasBatteryCharge(lenses.Battery)) {
			lenses = null;
			return false;
		}
		return true;
	}

	/// <summary>
	/// Returns the active battery ratio (0..1) for a Droid or suited player, or 1 when unsuited.
	/// </summary>
	public static float GetPrimaryPowerRatio(Human human) {
		if (!human.IsAlive()) return 1f;
		if (human.SpeciesClass == SpeciesClass.Robot) {
			return GetBatteryChargeRatio(human.RobotBattery);
		}
		BatteryCell suitBattery = human.Suit != null && human.Suit.AsThing.IsAlive() ? human.Suit.Battery : null;
		return suitBattery.IsAlive() ? GetBatteryChargeRatio(suitBattery) : 1f;
	}

	/// <summary>
	/// Reads <paramref name="atmos"/> temperature in Celsius when its total pressure exceeds <paramref name="minPressureKpa"/>.
	/// </summary>
	public static bool TryGetAtmosphereTemperatureC(Atmosphere atmos, float minPressureKpa, out float tempC) {
		tempC = 20f;
		if (atmos == null || atmos.PressureGassesAndLiquids.ToFloat() <= minPressureKpa) {
			return false;
		}
		tempC = atmos.Temperature.ToFloat() - 273.15f;
		return true;
	}

	/// <summary>
	/// Reads the effective breathing/environmental temperature in Celsius when pressure exceeds 0.25 kPa.
	/// </summary>
	public static bool TryGetEffectiveTemperatureC(Human human, bool hasClosedHelmet, out float tempC) {
		tempC = 20f;
		if (!human.IsAlive()) return false;

		Atmosphere atmos = hasClosedHelmet
			? (human.BreathingAtmosphere ?? human.WorldAtmosphere)
			: human.WorldAtmosphere;
		return TryGetAtmosphereTemperatureC(atmos, 0.25f, out tempC);
	}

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
	) => PlayerStormAndBpmHelper.TryGetStormExposure(human, suit, out isSolarStorm, out windIntensity, out emIntensity);

	/// <summary>
	/// Returns solar storm electromagnetic/radiation exposure in [0, 1] when exposed outdoors.
	/// </summary>
	public static float GetSolarStormExposure(Human human) {
		if (human == null) return 0f;
		return TryGetStormExposure(human, human.Suit, out bool isSolarStorm, out _, out float emIntensity) && isSolarStorm
			? emIntensity
			: 0f;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="status"/> is currently active in <see cref="StatusUpdates"/>.
	/// </summary>
	public static bool IsStatusActive(StatusUpdate status) =>
		status != null && (status._lastFlashState || status._lastStaticState);

	/// <summary>
	/// Returns the highest normalised damage ratio across body, brain, and lungs (or robot battery for Droids).
	/// </summary>
	public static float GetPeakOrganDamageRatio(Human human) {
		if (!human.IsAlive()) return 0f;
		float bodyDamage = GetThingDamageRatio(human);
		float brainDamage = GetThingDamageRatio(human.OrganBrain);
		Thing secondary = human.SpeciesClass == SpeciesClass.Robot ? (Thing)human.RobotBattery : human.OrganLungs;
		float organDamage = GetThingDamageRatio(secondary);
		return Mathf.Max(bodyDamage, Mathf.Max(brainDamage, organDamage));
	}

	/// <summary>Returns the clamped total damage ratio [0, 1] of <paramref name="thing"/>, or 0 if null/destroyed.</summary>
	private static float GetThingDamageRatio(Thing thing) =>
		thing.IsAlive() && thing.DamageState != null ? Mathf.Clamp01(thing.DamageState.TotalRatio) : 0f;

	/// <summary>
	/// Returns <c>true</c> when a Droid's torso battery slot is empty/missing and power is being drawn
	/// from a backup <see cref="BatteryCell"/> held in the left hand.
	/// </summary>
	public static bool IsUsingHandheldAuxBattery(Human human) {
		if (!human.IsAlive() || human.SpeciesClass != SpeciesClass.Robot) return false;
		if (HasBatteryCharge(human.UniformSlot?.Get<BatteryCell>())) {
			return false;
		}
		return human.LeftHandSlot != null
			&& human.LeftHandSlot.Contains<BatteryCell>(out BatteryCell handCell)
			&& HasBatteryCharge(handCell);
	}

	/// <summary>
	/// Returns <c>true</c> when an awake Droid has zero battery power remaining and is running on
	/// short-lived internal board capacitors before stun shutdown.
	/// </summary>
	public static bool IsDroidOnReserveCapacitor(Human human) {
		if (!human.IsAlive() || human.SpeciesClass != SpeciesClass.Robot) return false;
		if (human.IsDead || human.State != EntityState.Alive) return false;
		return !HasBatteryCharge(human.RobotBattery);
	}

	/// <summary>
	/// Returns the normalised damage ratio (0..1) of the Droid's active <see cref="Human.RobotBattery"/>.
	/// </summary>
	public static float GetDroidBatteryDamageRatio(Human human) {
		if (!human.IsAlive() || human.SpeciesClass != SpeciesClass.Robot) return 0f;
		return human.RobotBattery.IsAlive() && human.RobotBattery.DamageState != null
			? Mathf.Clamp01(human.RobotBattery.DamageState.TotalRatio)
			: 0f;
	}

	/// <summary>
	/// Returns unsealed liquid immersion depth in [0, 1] for a Droid wading or submerged in world/room liquid,
	/// or 0 when dry or sealed inside a full EVA suit and closed helmet.
	/// </summary>
	public static float GetDroidLiquidSubmersion(Human human) {
		if (!human.IsAlive() || human.SpeciesClass != SpeciesClass.Robot) return 0f;
		if (human.Suit != null && human.Suit.AsThing.IsAlive() && GetClosedEvaHelmet(human) != null) return 0f;

		if (GlobalAtmosphereLiquid.IsUnderGlobalLiquid(human.Position)) {
			return 1f;
		}
		Atmosphere worldAtmos = human.WorldAtmosphere;
		if (worldAtmos != null && !worldAtmos.IsGlobalAtmosphere && worldAtmos.LiquidVolumeRatio > 0.02f) {
			return Mathf.Clamp01((worldAtmos.LiquidVolumeRatio - 0.02f) / 0.58f);
		}
		return 0f;
	}

	/// <summary>
	/// Returns the resting cardiac rate in BPM for an organic <see cref="Human"/>.
	/// </summary>
	public static float GetRestingBpm(Human human) =>
		CardiacBpmModel.GetRestingBpm(human.IsAlive() && human.SpeciesClass == SpeciesClass.Zrilian);

	/// <summary>
	/// Computes the canonical target organic heart rate (BPM) shared by the Visor ECG trace,
	/// heartbeat audio, and beat-pulsing tunnel overlay. Incorporates species resting pulse,
	/// exertion, stress, G-load, trauma, hypoxia, suit leaks, dehydration, acute hits, and
	/// thermal response (shivering vs hypothermic bradycardia / Zrilian cold torpor).
	/// </summary>
	public static float ComputeOrganicTargetBpm(Human human, float speed, float acuteHitBoost = 0f) =>
		PlayerStormAndBpmHelper.ComputeOrganicTargetBpm(human, speed, acuteHitBoost);

	/// <summary>
	/// Advances <paramref name="currentBpm"/> towards <paramref name="targetBpm"/> using realistic
	/// asymmetric adrenaline onset vs recovery slew rates.
	/// </summary>
	public static float StepBpm(float currentBpm, float targetBpm, float dt, bool flatline) =>
		CardiacBpmModel.StepBpm(currentBpm, targetBpm, dt, flatline);
}
