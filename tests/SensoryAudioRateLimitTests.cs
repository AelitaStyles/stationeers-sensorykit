// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Xunit;

namespace Stationeers.SensoryKit.Tests;

/// <summary>
/// Unit tests for <see cref="SensoryRelayRateLimiter"/> monotonic tick windows, pruning, and session resets.
/// </summary>
public sealed class SensoryAudioRateLimitTests : IDisposable {
	public SensoryAudioRateLimitTests() => SensoryRelayRateLimiter.Clear();

	public void Dispose() => SensoryRelayRateLimiter.Clear();

	[Fact]
	public void TryRecord_EnforcesPerClientAndPerCueWindow() {
		long t0 = 10_000_000L;
		long halfWindow = SensoryRelayRateLimiter.MinIntervalTicks / 2;
		long fullWindow = SensoryRelayRateLimiter.MinIntervalTicks;

		Assert.True(SensoryRelayRateLimiter.TryRecord(1L, SensoryCueKind.DryCough, t0));
		Assert.False(SensoryRelayRateLimiter.TryRecord(1L, SensoryCueKind.DryCough, t0 + halfWindow));

		// Distinct cue kind on same client and distinct client on same cue are independent.
		Assert.True(SensoryRelayRateLimiter.TryRecord(1L, SensoryCueKind.ColdShiver, t0 + halfWindow));
		Assert.True(SensoryRelayRateLimiter.TryRecord(2L, SensoryCueKind.DryCough, t0 + halfWindow));

		// Allowed again once the full interval elapses.
		Assert.True(SensoryRelayRateLimiter.TryRecord(1L, SensoryCueKind.DryCough, t0 + fullWindow));
	}

	[Fact]
	public void TryRecord_AllowsResetAfterBackwardsClockJump() {
		long t0 = 100_000_000L;
		Assert.True(SensoryRelayRateLimiter.TryRecord(7L, SensoryCueKind.BruteHit, t0));
		Assert.True(SensoryRelayRateLimiter.TryRecord(7L, SensoryCueKind.BruteHit, t0 - 5000L));
	}

	[Fact]
	public void TryRecord_PrunesStaleEntriesAtThresholdAndClearEmptiesTable() {
		long t0 = 1_000_000L;
		for (int i = 0; i < SensoryRelayRateLimiter.PruneThresholdEntries; i++) {
			Assert.True(SensoryRelayRateLimiter.TryRecord(i + 1L, SensoryCueKind.DryCough, t0));
		}
		Assert.Equal(SensoryRelayRateLimiter.PruneThresholdEntries, SensoryRelayRateLimiter.TrackedCount);

		long staleTime = t0 + SensoryRelayRateLimiter.StaleEntryTicks + 1L;
		Assert.True(SensoryRelayRateLimiter.TryRecord(999L, SensoryCueKind.BurnSizzle, staleTime));
		Assert.Equal(1, SensoryRelayRateLimiter.TrackedCount);

		SensoryRelayRateLimiter.Clear();
		Assert.Equal(0, SensoryRelayRateLimiter.TrackedCount);
	}
}
