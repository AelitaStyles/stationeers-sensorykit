// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Atmospherics;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Atmospheric acoustic propagation, vacuum cutoff, helium pitch, and line-of-sight occlusion
/// queries shared by <see cref="SensoryAudioController"/> and <see cref="SensoryRemoteCuePlayer"/>.
/// </summary>
internal static class SensoryAudioAcoustics {
	/// <summary>Atmospheric pressure (kPa) at which airborne sound reaches full transmission gain.</summary>
	public const float FullAtmosPressureKpa = 3.0f;

	/// <summary>Minimum atmospheric pressure (kPa) required to propagate airborne cues across space.</summary>
	public const float VacuumCutoffKpa = 0.20f;

	/// <summary>
	/// Returns <c>true</c> when vanilla's suit voice alert narrator is currently speaking.
	/// </summary>
	public static bool IsSuitVoiceAlertSpeaking() =>
		StatusUpdates.Instance != null
		&& StatusUpdates.Instance.Audio != null
		&& StatusUpdates.Instance.Audio.isPlaying;

	/// <summary>
	/// Returns the local vocal volume multiplier based on whether the listener's EVA helmet is closed.
	/// </summary>
	public static float GetLocalHelmetVocalScale() => ListenerEffectManager.HelmetClosed ? 1.0f : 0.62f;

	/// <summary>
	/// Plays the vanilla Droid electrical failure sound on <paramref name="human"/>.
	/// </summary>
	public static void PlayDroidElectricalFailure(Human human, float volume) {
		if (human != null) {
			human.PlaySound(Defines.Sounds.ElectricalFailure, volume, 1f);
		}
	}

	/// <summary>
	/// Returns <c>true</c> for emergency airway states that must never be overridden by thermal or reflex logic.
	/// </summary>
	public static bool IsEmergencyAirwayState(BreathingState state) =>
		state is BreathingState.NoAir or BreathingState.FirstBreath or BreathingState.Toxin or BreathingState.LowPressure;

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/> has breathable gas pressure (&gt;= 0.5 kPa)
	/// and is not in an emergency airway state (<c>NoAir</c>, <c>FirstBreath</c>, <c>Toxin</c>, <c>LowPressure</c>).
	/// </summary>
	public static bool CanUseVocalTractForReflex(Human human) =>
		HasBreathableMedium(human)
		&& human.State == EntityState.Alive
		&& !IsEmergencyAirwayState(human.BreathingState);

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/>'s breathing atmosphere has at least 0.5 kPa of gas.
	/// </summary>
	public static bool HasBreathableMedium(Human human) =>
		human != null && GetAtmospherePressureKpa(human.BreathingAtmosphere) >= 0.5f;

	/// <summary>
	/// Returns <c>true</c> when <paramref name="human"/>'s exterior world atmosphere has enough gas
	/// (&gt;= 0.2 kPa) to radiate airborne sound to nearby multiplayer peers.
	/// </summary>
	public static bool HasAudibleWorldAtmosphere(Human human) =>
		human != null && GetAtmospherePressureKpa(human.WorldAtmosphere) >= VacuumCutoffKpa;

	/// <summary>
	/// Reads gas + liquid pressure in kPa for <paramref name="atmos"/>, or 0 when <c>null</c>.
	/// </summary>
	public static float GetAtmospherePressureKpa(Atmosphere atmos) =>
		atmos != null ? atmos.PressureGassesAndLiquids.ToFloat() : 0f;

	/// <summary>
	/// Returns a helium voice pitch multiplier when breathing &gt; 1 kPa of Helium, matching vanilla breathing.
	/// </summary>
	public static float GetHeliumPitch(Human human) =>
		human != null && human.BreathingAtmosphere != null && human.BreathingAtmosphere.PartialPressureHelium.ToFloat() > 1.0f
			? 1.32f
			: 1.0f;

	/// <summary>
	/// Verifies the acoustic path between <paramref name="sourceHuman"/> and <paramref name="localHuman"/>
	/// has no vacuum gap, returning the minimum pressure along the path in kPa.
	/// </summary>
	public static bool TryComputePathPressureKpa(
		Human sourceHuman,
		Human localHuman,
		Vector3 sourcePos,
		Vector3 listenerPos,
		bool isVocalCue,
		out float minPathKpa
	) {
		minPathKpa = 0f;
		float sourceKpa = GetAtmospherePressureKpa(sourceHuman.WorldAtmosphere);
		float listenerKpa = GetAtmospherePressureKpa(localHuman.WorldAtmosphere);
		if (sourceKpa < VacuumCutoffKpa || listenerKpa < VacuumCutoffKpa) return false;

		if (isVocalCue && GetAtmospherePressureKpa(sourceHuman.BreathingAtmosphere) < 0.5f) {
			return false;
		}

		minPathKpa = Mathf.Min(sourceKpa, listenerKpa);
		if (sourceHuman.Room == localHuman.Room) return true;

		return TrySampleMidpointPressures(sourcePos, listenerPos, ref minPathKpa);
	}

	/// <summary>
	/// Computes effective remote cue gain and whether the occluded mixer group should be used.
	/// </summary>
	public static void ComputeRemoteAcoustics(
		Human sourceHuman,
		Human localHuman,
		Vector3 sourcePos,
		Vector3 listenerPos,
		bool isVocalCue,
		float minPathKpa,
		float volume,
		float masterVol,
		out float finalGain,
		out bool useOccludedMixer
	) {
		float atmosGain = Mathf.Clamp01(minPathKpa / FullAtmosPressureKpa);
		bool sourceHelmetMuffled = isVocalCue && PlayerStateHelper.GetClosedEvaHelmet(sourceHuman) != null;
		bool wallOccluded = sourceHuman.Room != localHuman.Room
			|| IsLineOfSightOccluded(listenerPos, sourcePos, sourceHuman, localHuman);

		float muffleGain = 1.0f;
		if (sourceHelmetMuffled) muffleGain *= 0.42f;
		if (wallOccluded) muffleGain *= 0.48f;

		finalGain = Mathf.Clamp01(volume) * atmosGain * muffleGain * masterVol;
		useOccludedMixer = wallOccluded || sourceHelmetMuffled;
	}

	/// <summary>
	/// Samples three intermediate grid cells between source and listener, rejecting paths that cross vacuum.
	/// </summary>
	private static bool TrySampleMidpointPressures(Vector3 sourcePos, Vector3 listenerPos, ref float minPathKpa) {
		GridController world = GridController.World;
		AtmosphericsController atmosCtrl = world != null ? world.AtmosphericsController : null;
		if (atmosCtrl == null) return true;

		for (int step = 1; step <= 3; step++) {
			Vector3 samplePos = Vector3.Lerp(sourcePos, listenerPos, step * 0.25f);
			Atmosphere midAtmos = atmosCtrl.SampleGlobalAtmosphere(new WorldGrid(samplePos));
			float midKpa = GetAtmospherePressureKpa(midAtmos);
			if (midKpa < VacuumCutoffKpa) return false;
			minPathKpa = Mathf.Min(minPathKpa, midKpa);
		}
		return true;
	}

	/// <summary>
	/// Casts an occlusion ray between listener and source, ignoring hits on either character's own colliders.
	/// </summary>
	private static bool IsLineOfSightOccluded(Vector3 listenerPos, Vector3 sourcePos, Human sourceHuman, Human localHuman) {
		Vector3 delta = sourcePos - listenerPos;
		float dist = delta.magnitude;
		if (dist <= 0.25f) return false;

		int mask = GameAudioSource.OcclusionLayerMask.value;
		if (mask == 0) return false;

		if (!Physics.Raycast(listenerPos, delta / dist, out RaycastHit hit, dist - 0.05f, mask, QueryTriggerInteraction.Ignore)) {
			return false;
		}
		Thing hitThing = Thing.Find(hit.collider);
		return hitThing == null || (!ReferenceEquals(hitThing, sourceHuman) && !ReferenceEquals(hitThing, localHuman));
	}
}
