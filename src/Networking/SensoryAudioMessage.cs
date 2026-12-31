// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace Stationeers.SensoryKit;

/// <summary>
/// Compact network message (12 bytes: 8 for the entity id, 4 for the cue fields) broadcasting an external sensory audio cue from a player
/// so nearby peers hear it in 3D space.
/// </summary>
public sealed class SensoryAudioMessage : INetworkMessage {
	/// <summary>Reference id of the <see cref="Human"/> that made the sound.</summary>
	public long EntityId { get; set; }

	/// <summary>Which cue to play.</summary>
	public SensoryCueKind CueKind { get; set; }

	/// <summary>Index of the clip variant to play (wrapped by the receiver).</summary>
	public byte Variant { get; set; }

	/// <summary>Pitch quantised by <see cref="SensoryAudioCodec.EncodePitch"/>.</summary>
	public byte PitchByte { get; set; }

	/// <summary>Volume quantised by <see cref="SensoryAudioCodec.EncodeVolume"/>.</summary>
	public byte VolumeByte { get; set; }

	private static readonly CooldownRateLimiter<(long ClientId, SensoryCueKind Kind)> RelayRateLimiter =
		new(minIntervalSeconds: 0.18, staleEntrySeconds: 60.0, pruneThreshold: 64);

	/// <summary>
	/// Clears server-side relay rate-limit tracking on world teardown.
	/// </summary>
	internal static void ClearSessionState() => RelayRateLimiter.Clear();

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(EntityId);
		writer.WriteByte((byte)CueKind);
		writer.WriteByte(Variant);
		writer.WriteByte(PitchByte);
		writer.WriteByte(VolumeByte);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		EntityId = reader.ReadInt64();
		CueKind = SensoryAudioCodec.DecodeCueKind(reader.ReadByte());
		Variant = reader.ReadByte();
		PitchByte = reader.ReadByte();
		VolumeByte = reader.ReadByte();
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (!SensoryHost.IsInitialised || SensoryHost.RefreshYieldIfNeeded() || EntityId <= 0 || CueKind == SensoryCueKind.None) {
			return;
		}

		if (!ThingLifetime.TryFindAlive(EntityId, out Human sourceHuman)) return;

		if (NetworkManager.IsServer && !TryValidateAndRecordRelay(clientId, sourceHuman)) {
			return;
		}

		TryPlayLocalRemoteCue(sourceHuman);

		if (NetworkManager.IsServer) {
			this.SendAll(clientId);
		}
	}

	/// <summary>
	/// Verifies sender ownership and enforces the per-client, per-cue server relay rate limit.
	/// </summary>
	private bool TryValidateAndRecordRelay(long clientId, Human sourceHuman) =>
		SenderOwnsEntity(clientId, sourceHuman)
		&& RelayRateLimiter.TryAcquire((clientId, CueKind), Stopwatch.GetTimestamp());

	/// <summary>
	/// Returns <c>true</c> if <paramref name="clientId"/> owns <paramref name="sourceHuman"/> via registered character or brain client id.
	/// </summary>
	private bool SenderOwnsEntity(long clientId, Human sourceHuman) {
		if (HeldItemValidation.TryResolveAliveSender(clientId, out Human senderHuman) && senderHuman.ReferenceId == EntityId) {
			return true;
		}
		return clientId >= 0 && sourceHuman.OrganBrain != null && sourceHuman.OrganBrain.ClientId == (ulong)clientId;
	}

	/// <summary>
	/// Plays the decoded cue locally on non-headless builds when it originated from another player.
	/// </summary>
	private void TryPlayLocalRemoteCue(Human sourceHuman) {
		if (ModRuntime.IsHeadless || ReferenceEquals(sourceHuman, InventoryManager.ParentHuman)) {
			return;
		}
		SensoryFeedbackController.PlayRemoteCue(
			sourceHuman,
			CueKind,
			Variant,
			SensoryAudioCodec.DecodePitch(PitchByte),
			SensoryAudioCodec.DecodeVolume(VolumeByte)
		);
	}
}
