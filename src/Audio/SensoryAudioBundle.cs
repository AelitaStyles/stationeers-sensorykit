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
/// Loads and caches sensory <see cref="AudioClip"/> assets from the consuming mod's embedded
/// <c>.wav</c> resources (PCM or IMA-ADPCM) via <see cref="EmbeddedAssetPack"/>. Returns <c>null</c>
/// when a clip is unavailable so callers can fall back to procedural audio.
/// </summary>
internal static class SensoryAudioBundle {
	private static readonly Assembly ExecutingAssembly = Assembly.GetExecutingAssembly();
	private static readonly string AssemblyName = ExecutingAssembly.GetName().Name;

	private static readonly EmbeddedAssetPack AssetPack = new(
		ExecutingAssembly,
		AssemblyName + ".Assets."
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

		ClipCache[clipName] = clip;
		return clip;
	}

	/// <summary>
	/// Clears cached clip references and unloads owned audio assets on plugin shutdown.
	/// </summary>
	public static void Unload() {
		ClipCache.Clear();
		AssetPack.Unload();
	}
}
