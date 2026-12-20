// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Entities;
using CharacterCustomisation;
using HarmonyLib;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Harmony patches coordinating vanilla respiratory state with the 4-channel sensory audio system:
/// prevents empty hunger/thirst bars and mild cold from triggering endless frantic panting,
/// engages evaporative panting in high heat, and arbitrates single-airway vocal reflexes.
/// </summary>
internal static class SensoryPatches {
	private static float _savedPreTickStress;
	private static bool _hadRealStressTrigger;
	private static bool _insideBreathingTick;

	/// <summary>
	/// Prevents vanilla <c>Human.UpdateBreathingAudio</c> from pegging <c>Stress = 1</c> every frame
	/// solely because <c>Nutrition &lt;= 0</c> or <c>Hydration &lt;= 0</c> while sensory audio is active,
	/// preserving genuine trauma, lung damage, lava, stun, and critical near-death stress.
	/// </summary>
	[HarmonyPatch(typeof(Human), "UpdateBreathingAudio")]
	private static class CalmMetabolicStressPatch {
		/// <summary>
		/// Captures pre-tick stress and checks whether an acute non-metabolic stressor is present.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(Human __instance) {
			_insideBreathingTick = false;
			_hadRealStressTrigger = true;
			if (!IsActiveLocalOrganic(__instance)) return;

			_insideBreathingTick = true;
			_savedPreTickStress = __instance.Stress;
			_hadRealStressTrigger = HasRealNonMetabolicStressTrigger(__instance);
		}

		/// <summary>
		/// Restores natural stress decay on frames where <c>PlayBreathAudio</c> did not run if empty
		/// nutrition/hydration was the only reason vanilla pegged <c>Stress = 1</c>.
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Human __instance) {
			RestoreFalseMetabolicStress(__instance);
		}

		/// <summary>
		/// Clears the breathing-tick flag even if the patched method throws.
		/// </summary>
		[HarmonyFinalizer]
		private static Exception Finalizer(Exception __exception) {
			_insideBreathingTick = false;
			return __exception;
		}

		/// <summary>
		/// Returns <c>true</c> when an acute non-metabolic stressor (lava, active lung damage, stun, or critical trauma)
		/// justifies vanilla's elevated breathing stress.
		/// </summary>
		private static bool HasRealNonMetabolicStressTrigger(Human human) {
			if (CameraController.AlreadyLavaCam) return true;
			if (human.OrganLungs != null && human.OrganLungs.DamageEfficiency < human._lungsLastDamageEfficiency) {
				return true;
			}
			return human.DamageState != null && (human.DamageState.Stun > 0f || human.DamageState.TotalRatio > 0.70f);
		}
	}

	/// <summary>
	/// Refines <see cref="Human.UpdateBreathingState"/> for realistic species thermal physiology:
	/// demotes vanilla's <c>&lt; -10 °C</c> cold-panting when cold is the sole trigger (so Humans
	/// breathe tensely between shivers and Zrilians stay calm in torpor), while engaging
	/// <see cref="BreathingState.Stressed"/> earlier in genuine heatstroke.
	/// </summary>
	[HarmonyPatch(typeof(Human), "UpdateBreathingState")]
	private static class RealisticThermalBreathingPatch {
		/// <summary>
		/// Clears false starvation/thirst stress right before <c>UpdateBreathingState</c> evaluates <c>Stress</c>.
		/// </summary>
		[HarmonyPrefix]
		private static void Prefix(Human __instance) {
			RestoreFalseMetabolicStress(__instance);
		}

		/// <summary>
		/// Adjusts <see cref="Human.BreathingState"/> for cold shivering/torpor vs heatstroke panting
		/// without touching emergency airway states (<c>NoAir</c>, <c>FirstBreath</c>, <c>Toxin</c>, <c>LowPressure</c>).
		/// </summary>
		[HarmonyPostfix]
		private static void Postfix(Human __instance) {
			if (!IsActiveLocalOrganic(__instance)) return;

			BreathingState state = __instance.BreathingState;
			if (IsEmergencyAirwayState(state)) return;

			bool sealedHelmet = PlayerStateHelper.GetClosedEvaHelmet(__instance) != null;
			if (!PlayerStateHelper.TryGetEffectiveTemperatureC(__instance, sealedHelmet, out float tempC)) {
				return;
			}

			float hotThresh = __instance.SpeciesClass == SpeciesClass.Zrilian ? 62f : 46f;
			ApplyThermalBreathingState(__instance, state, tempC, hotThresh);
		}

		/// <summary>
		/// Returns <c>true</c> for emergency airway states that must never be overridden by thermal breathing logic.
		/// </summary>
		private static bool IsEmergencyAirwayState(BreathingState state) =>
			state is BreathingState.NoAir or BreathingState.FirstBreath or BreathingState.Toxin or BreathingState.LowPressure;

		/// <summary>
		/// Demotes cold-only stressed panting back to calm/exertion breathing and engages stressed panting in high heat.
		/// </summary>
		private static void ApplyThermalBreathingState(Human human, BreathingState state, float tempC, float hotThresh) {
			// If vanilla forced Stressed solely due to < -10 °C cold (no heat, no acute stress, no overpressure),
			// step back to Exertion/Relaxed so Humans shiver cleanly and Zrilians enter calm cold brumation.
			if (state == BreathingState.Stressed) {
				if (!HasGenuineHyperventilation(human, tempC, hotThresh)) {
					human.BreathingState = human.Exertion >= 0.7f
						? BreathingState.Exertion
						: BreathingState.Relaxed;
				}
				return;
			}

			if (tempC > hotThresh && IsCalmBreathingState(state)) {
				human.BreathingState = BreathingState.Stressed;
			}
		}

		/// <summary>
		/// Returns <c>true</c> when heat, acute stress, or breathing overpressure legitimately drives hyperventilation.
		/// </summary>
		private static bool HasGenuineHyperventilation(Human human, float tempC, float hotThresh) {
			bool overpressure = human.BreathingAtmosphere != null
				&& human.BreathingAtmosphere.PressureGassesAndLiquids > Chemistry.Limits.PressureMaximumSafe;
			return tempC > hotThresh || human.Stress > 0.1f || overpressure;
		}

		/// <summary>
		/// Returns <c>true</c> for non-stressed normal breathing states eligible for heatstroke promotion.
		/// </summary>
		private static bool IsCalmBreathingState(BreathingState state) =>
			state is BreathingState.Relaxed or BreathingState.Exertion or BreathingState.ToExertion or BreathingState.ToRelaxed;
	}

	/// <summary>
	/// Single-airway gate on <see cref="Human.PlayBreathAudio"/>: holds off vanilla breath clips while
	/// a Channel 1 vocal cue or post-cue recovery pause is active, and hands the airway to queued
	/// cough/shiver reflexes cleanly at the end of an exhale cycle.
	/// </summary>
	[HarmonyPatch(typeof(Human), "PlayBreathAudio")]
	private static class VocalTractArbiterPatch {
		/// <summary>
		/// Arbitrates between vanilla breathing and active/queued Channel 1 vocal cues.
		/// </summary>
		[HarmonyPrefix]
		private static bool Prefix(Human __instance) {
			if (!IsSensoryAudioEnabled() || __instance == null || !ReferenceEquals(__instance, InventoryManager.ParentHuman)) {
				return true;
			}
			if (SensoryAudioController.ShouldHoldBreathAudio) {
				return false;
			}
			return !SensoryAudioController.TryConsumePendingVocalCue(__instance);
		}
	}

	/// <summary>
	/// Returns <c>true</c> when this copy of the kit owns local sensory audio on a non-headless client.
	/// </summary>
	private static bool IsSensoryAudioEnabled() =>
		!GameManager.IsBatchMode && !SensoryHost.IsYielded && SensoryConfig.EffectiveSensoryAudio;

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/> is the alive, local, organic player and sensory audio is active.
	/// </summary>
	private static bool IsActiveLocalOrganic(Human human) =>
		IsSensoryAudioEnabled()
		&& human != null
		&& ReferenceEquals(human, InventoryManager.ParentHuman)
		&& human.SpeciesClass != SpeciesClass.Robot
		&& human.State == EntityState.Alive;

	/// <summary>
	/// Restores decayed pre-tick stress when empty hunger/hydration was the sole cause of vanilla's <c>Stress = 1</c>.
	/// </summary>
	private static void RestoreFalseMetabolicStress(Human human) {
		if (!_insideBreathingTick || _hadRealStressTrigger || !IsActiveLocalOrganic(human)) return;
		if (human.Nutrition <= 0f || human.Hydration <= 0f) {
			human.Stress = Mathf.Clamp01(_savedPreTickStress - 0.1f * Time.deltaTime);
		}
	}
}
