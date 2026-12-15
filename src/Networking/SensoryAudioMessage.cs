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
	public long EntityId;

	/// <summary>Which cue to play.</summary>
	public SensoryCueKind CueKind;

	/// <summary>Index of the clip variant to play (wrapped by the receiver).</summary>
	public byte Variant;

	/// <summary>Pitch quantised by <see cref="SensoryAudioCodec.EncodePitch"/>.</summary>
	public byte PitchByte;

	/// <summary>Volume quantised by <see cref="SensoryAudioCodec.EncodeVolume"/>.</summary>
	public byte VolumeByte;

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
	public void Process(long hostId) {
		if (EntityId <= 0 || CueKind == SensoryCueKind.None) return;

		Human sourceHuman = Thing.Find<Human>(EntityId);
		if (!sourceHuman.IsAlive()) return;

		if (NetworkManager.IsServer) {
			Human senderHuman = Client.Find(hostId)?.RegisteredHuman;
			bool ownsEntity = (senderHuman.IsAlive() && senderHuman.ReferenceId == EntityId)
				|| (hostId >= 0 && sourceHuman.OrganBrain != null && sourceHuman.OrganBrain.ClientId == (ulong)hostId);
			if (!ownsEntity) return;

			float now = Time.unscaledTime;
			var rateKey = (hostId, CueKind);
			if (LastRelayTimeByHostAndKind.TryGetValue(rateKey, out float lastTime) && now - lastTime < ServerMinIntervalSeconds) {
				return;
			}
			LastRelayTimeByHostAndKind[rateKey] = now;
		}

		if (!GameManager.IsBatchMode && !ReferenceEquals(sourceHuman, InventoryManager.ParentHuman)) {
			SensoryFeedbackController.PlayRemoteCue(
				sourceHuman,
				CueKind,
				Variant,
				SensoryAudioCodec.DecodePitch(PitchByte),
				SensoryAudioCodec.DecodeVolume(VolumeByte)
			);
		}

		if (NetworkManager.IsServer) {
			this.SendAll(hostId);
		}
	}
}
