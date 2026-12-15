// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts;
using Stationeers.PrefabKit;
using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Loads and caches sensory <see cref="AudioClip"/> assets from the consuming mod's embedded resources
/// via <see cref="EmbeddedAssetPack"/> (<c>.wav</c> PCM or IMA-ADPCM), falling back to a legacy embedded
/// Unity AssetBundle (<c>{Assembly}.Assets.{assembly}.assets</c>) for unmigrated mods. Returns <c>null</c>
/// when neither source contains the clip so callers can fall back to procedural audio.
/// </summary>
internal static class SensoryAudioBundle {
	private const string SentinelClipName = "heartbeat_s1";

	private static readonly Assembly ExecutingAssembly = Assembly.GetExecutingAssembly();
	private static readonly string AssemblyName = ExecutingAssembly.GetName().Name;
	private static readonly string BundleFileName = AssemblyName.ToLowerInvariant() + ".assets";
	private static readonly string EmbeddedResourceName = AssemblyName + ".Assets." + BundleFileName;

	private static readonly EmbeddedAssetPack AssetPack = new(
		ExecutingAssembly,
		AssemblyName + ".Assets."
	);

	private static readonly EmbeddedBundleHandle LegacyHandle = new(
		ExecutingAssembly,
		BundleFileName,
		EmbeddedResourceName,
		SentinelClipName
	);

	private static readonly Dictionary<string, AudioClip> ClipCache = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Looks up an <see cref="AudioClip"/> by its canonical asset name (without file extension).
	/// Returns <c>null</c> on headless servers or when the clip is unavailable.
	/// </summary>
	public static AudioClip GetClip(string clipName) {
		if (GameManager.IsBatchMode || string.IsNullOrEmpty(clipName)) return null;

		if (ClipCache.TryGetValue(clipName, out AudioClip cached)) {
			return cached;
		}

		AudioClip clip = null;
		try {
			clip = AssetPack.LoadAudioClip(clipName);
		} catch (Exception ex) {
			SensoryHost.Log?.LogWarning($"[Sensory] Failed to decode embedded audio '{clipName}': {ex.Message}");
		}

		if (clip == null) {
			AssetBundle bundle = LegacyHandle.Load(
				logInfo: msg => SensoryHost.Log?.LogInfo($"[Sensory] {msg}"),
				logWarning: msg => SensoryHost.Log?.LogWarning($"[Sensory] {msg} (falling back to procedural/vanilla)")
			);
			if (bundle != null) {
				clip = EmbeddedBundleLoader.FindAssetByNames<AudioClip>(bundle, clipName);
			}
		}

		ClipCache[clipName] = clip;
		return clip;
	}

	/// <summary>
	/// Clears cached clip references and unloads owned audio assets on plugin shutdown.
	/// </summary>
	public static void Unload() {
		ClipCache.Clear();
		AssetPack.Unload();
		LegacyHandle.Unload(unloadAllLoadedObjects: true);
	}
}
