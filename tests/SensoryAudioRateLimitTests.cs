// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ModKit;
using Xunit;

namespace Stationeers.SensoryKit.Tests;

/// <summary>
/// Unit tests verifying <see cref="CooldownRateLimiter{TKey}"/> behaviour for sensory cue relay windows.
/// </summary>
public sealed class SensoryAudioRateLimitTests {
	private static CooldownRateLimiter<(long ClientId, SensoryCueKind Kind)> CreateLimiter() =>
		new(minIntervalSeconds: 0.18, staleEntrySeconds: 60.0, pruneThreshold: 64);

	[Fact]
	public void TryAcquire_EnforcesPerClientAndPerCueWindow() {
		var limiter = CreateLimiter();
		long t0 = 10_000_000L;
		long halfWindow = limiter.MinIntervalTicks / 2;
		long fullWindow = limiter.MinIntervalTicks;

		Assert.True(limiter.TryAcquire((1L, SensoryCueKind.DryCough), t0));
		Assert.False(limiter.TryAcquire((1L, SensoryCueKind.DryCough), t0 + halfWindow));

		// Distinct cue kind on same client and distinct client on same cue are independent.
		Assert.True(limiter.TryAcquire((1L, SensoryCueKind.ColdShiver), t0 + halfWindow));
		Assert.True(limiter.TryAcquire((2L, SensoryCueKind.DryCough), t0 + halfWindow));

		// Allowed again once the full interval elapses.
		Assert.True(limiter.TryAcquire((1L, SensoryCueKind.DryCough), t0 + fullWindow));
	}

	[Fact]
	public void TryAcquire_AllowsResetAfterBackwardsClockJump() {
		var limiter = CreateLimiter();
		long t0 = 100_000_000L;
		Assert.True(limiter.TryAcquire((7L, SensoryCueKind.BruteHit), t0));
		Assert.True(limiter.TryAcquire((7L, SensoryCueKind.BruteHit), t0 - 5000L));
	}

	[Fact]
	public void TryAcquire_PrunesStaleEntriesAtThresholdAndClearEmptiesTable() {
		var limiter = CreateLimiter();
		long t0 = 1_000_000L;
		for (int i = 0; i < limiter.PruneThreshold; i++) {
			Assert.True(limiter.TryAcquire((i + 1L, SensoryCueKind.DryCough), t0));
		}
		Assert.Equal(limiter.PruneThreshold, limiter.TrackedCount);

		long staleTime = t0 + limiter.StaleEntryTicks + 1L;
		Assert.True(limiter.TryAcquire((999L, SensoryCueKind.BurnSizzle), staleTime));
		Assert.Equal(1, limiter.TrackedCount);

		limiter.Clear();
		Assert.Equal(0, limiter.TrackedCount);
	}
}
