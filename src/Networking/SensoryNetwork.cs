// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using LaunchPadBooster;
using Stationeers.ModKit.Networking;

namespace Stationeers.SensoryKit;

/// <summary>
/// Registers and sends the sensory network messages of the consuming mod.
/// </summary>
internal static class SensoryNetwork {
	/// <summary>
	/// Registers <see cref="SensoryAudioMessage"/> on the consuming mod's booster instance.
	/// </summary>
	public static void Register(Mod mod) {
		if (mod == null) return;
		mod.Networking.RegisterMessage<SensoryAudioMessage>();
	}

	/// <summary>
	/// Sends an external sensory audio cue for <paramref name="entityId"/> to the other players.
	/// Clients send to the host, which validates and relays it.
	/// </summary>
	public static void SendAudio(long entityId, SensoryCueKind cueKind, byte variant, float pitch, float volume) {
		if (!SensoryHost.IsInitialised || SensoryHost.RefreshYieldIfNeeded() || entityId <= 0 || cueKind == SensoryCueKind.None) {
			return;
		}
		if (!NetworkManager.IsClient && !NetworkManager.IsServer) return;

		SensoryAudioMessage msg = new() {
			EntityId = entityId,
			CueKind = cueKind,
			Variant = variant,
			PitchByte = SensoryAudioCodec.EncodePitch(pitch),
			VolumeByte = SensoryAudioCodec.EncodeVolume(volume)
		};

		msg.SendToPeers();
	}
}
