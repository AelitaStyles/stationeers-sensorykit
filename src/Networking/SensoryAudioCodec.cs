// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// External sensory audio cues audible to nearby players in multiplayer.
/// Internal cues (heartbeat, stomach rumble, tinnitus, Geiger, visor static) stay local.
/// </summary>
public enum SensoryCueKind : byte {
	/// <summary>No cue / sentinel value.</summary>
	None = 0,
	/// <summary>Dehydration or throat-irritation dry cough.</summary>
	DryCough = 1,
	/// <summary>Hypothermia shiver vocalisation.</summary>
	ColdShiver = 2,
	/// <summary>Blunt physical impact body thud.</summary>
	BruteHit = 3,
	/// <summary>Thermal burn sizzle.</summary>
	BurnSizzle = 4,
	/// <summary>Strained Droid actuator servo whine.</summary>
	DroidServo = 5,
	/// <summary>Droid electrical fault spark/failure cue.</summary>
	DroidFault = 6
}

/// <summary>
/// Pure wire-quantisation helpers for <see cref="SensoryAudioMessage"/> pitch, volume, and cue-kind fields.
/// </summary>
internal static class SensoryAudioCodec {
	/// <summary>
	/// Encodes a pitch in [0.5, 1.5] into a single byte.
	/// </summary>
	public static byte EncodePitch(float pitch) {
		if (float.IsNaN(pitch)) pitch = 1f;
		return (byte)Mathf.RoundToInt(Mathf.InverseLerp(0.5f, 1.5f, Mathf.Clamp(pitch, 0.5f, 1.5f)) * 255f);
	}

	/// <summary>
	/// Decodes a quantised pitch byte back to [0.5, 1.5].
	/// </summary>
	public static float DecodePitch(byte encoded) =>
		Mathf.Lerp(0.5f, 1.5f, encoded / 255f);

	/// <summary>
	/// Encodes a normalised volume in [0, 1] into a single byte.
	/// </summary>
	public static byte EncodeVolume(float volume) {
		if (float.IsNaN(volume)) volume = 0f;
		return (byte)Mathf.RoundToInt(Mathf.Clamp01(volume) * 255f);
	}

	/// <summary>
	/// Decodes a quantised volume byte back to [0, 1].
	/// </summary>
	public static float DecodeVolume(byte encoded) => encoded / 255f;

	/// <summary>
	/// Validates a raw wire byte as a known <see cref="SensoryCueKind"/>, returning <see cref="SensoryCueKind.None"/> if out of range.
	/// </summary>
	public static SensoryCueKind DecodeCueKind(byte rawKind) =>
		rawKind <= (byte)SensoryCueKind.DroidFault ? (SensoryCueKind)rawKind : SensoryCueKind.None;
}

/// <summary>
/// Monotonic-tick per-client, per-cue server relay rate limiter with bounded stale-entry pruning.
/// </summary>
internal static class SensoryRelayRateLimiter {
	internal const double MinIntervalSeconds = 0.18;
	internal const double StaleEntrySeconds = 60.0;
	internal const int PruneThresholdEntries = 64;

	internal static readonly long MinIntervalTicks = (long)(MinIntervalSeconds * Stopwatch.Frequency);
	internal static readonly long StaleEntryTicks = (long)(StaleEntrySeconds * Stopwatch.Frequency);

	private static readonly Dictionary<(long ClientId, SensoryCueKind Kind), long> LastRelayTicks = new();

	/// <summary>Number of tracked rate-limit keys currently held in memory.</summary>
	internal static int TrackedCount => LastRelayTicks.Count;

	/// <summary>Clears all tracked relay timestamps (call on world teardown).</summary>
	public static void Clear() => LastRelayTicks.Clear();

	/// <summary>
	/// Returns <c>true</c> and records <paramref name="nowTicks"/> when (<paramref name="clientId"/>, <paramref name="cueKind"/>)
	/// has exceeded <see cref="MinIntervalTicks"/> since its previous accepted relay.
	/// </summary>
	public static bool TryRecord(long clientId, SensoryCueKind cueKind, long nowTicks) {
		if (LastRelayTicks.Count >= PruneThresholdEntries) {
			PruneStaleEntries(nowTicks);
		}
		var key = (clientId, cueKind);
		if (LastRelayTicks.TryGetValue(key, out long lastTicks)) {
			long elapsed = nowTicks - lastTicks;
			if (elapsed >= 0L && elapsed < MinIntervalTicks) {
				return false;
			}
		}
		LastRelayTicks[key] = nowTicks;
		return true;
	}

	/// <summary>Removes entries older than <see cref="StaleEntryTicks"/> or ahead of <paramref name="nowTicks"/>.</summary>
	private static void PruneStaleEntries(long nowTicks) {
		List<(long ClientId, SensoryCueKind Kind)> stale = null;
		foreach (KeyValuePair<(long ClientId, SensoryCueKind Kind), long> pair in LastRelayTicks) {
			long age = nowTicks - pair.Value;
			if (age > StaleEntryTicks || age < 0L) {
				stale ??= new List<(long, SensoryCueKind)>();
				stale.Add(pair.Key);
			}
		}
		if (stale == null) return;
		for (int i = 0; i < stale.Count; i++) {
			LastRelayTicks.Remove(stale[i]);
		}
	}
}
