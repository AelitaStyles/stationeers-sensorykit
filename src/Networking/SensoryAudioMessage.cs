// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Compact network message (12 bytes: 8 for the entity id, 4 for the cue fields) broadcasting an external sensory audio cue from a player
/// so nearby peers hear it in 3D space.
/// </summary>
public sealed class SensoryAudioMessage : INetworkMessage {
	private const float ServerMinIntervalSeconds = 0.18f;
	private static readonly Dictionary<(long HostId, SensoryCueKind Kind), float> LastRelayTimeByHostAndKind = new();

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

	/// <summary>
	/// Clears server-side relay rate-limit tracking on world teardown.
	/// </summary>
	internal static void ClearSessionState() => LastRelayTimeByHostAndKind.Clear();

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
		if (SensoryHost.IsYielded || EntityId <= 0 || CueKind == SensoryCueKind.None) return;

		Human sourceHuman = Thing.Find<Human>(EntityId);
		if (!sourceHuman.IsAlive()) return;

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
	private bool TryValidateAndRecordRelay(long clientId, Human sourceHuman) {
		if (!SenderOwnsEntity(clientId, sourceHuman)) return false;

		float now = Time.unscaledTime;
		var rateKey = (clientId, CueKind);
		if (LastRelayTimeByHostAndKind.TryGetValue(rateKey, out float lastTime) && now - lastTime < ServerMinIntervalSeconds) {
			return false;
		}
		LastRelayTimeByHostAndKind[rateKey] = now;
		return true;
	}

	/// <summary>
	/// Returns <c>true</c> if <paramref name="clientId"/> owns <paramref name="sourceHuman"/> via registered character or brain client id.
	/// </summary>
	private bool SenderOwnsEntity(long clientId, Human sourceHuman) {
		Human senderHuman = Client.Find(clientId)?.RegisteredHuman;
		if (senderHuman.IsAlive() && senderHuman.ReferenceId == EntityId) {
			return true;
		}
		return clientId >= 0 && sourceHuman.OrganBrain != null && sourceHuman.OrganBrain.ClientId == (ulong)clientId;
	}

	/// <summary>
	/// Plays the decoded cue locally on non-headless builds when it originated from another player.
	/// </summary>
	private void TryPlayLocalRemoteCue(Human sourceHuman) {
		if (GameManager.IsBatchMode || ReferenceEquals(sourceHuman, InventoryManager.ParentHuman)) {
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
