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
/// Loads and caches sensory <see cref="AudioClip"/> assets from the consuming mod's embedded AssetBundle,
/// named <c>{Assembly}.Assets.{assembly}.assets</c> (for example <c>MaydayMedical.Assets.maydaymedical.assets</c>).
/// Reuses an already-loaded copy of the shared audio bundle when multiple mods ship it, avoiding Unity CAB
/// archive collisions. Returns <c>null</c> when the bundle is absent so callers can fall back to procedural audio.
/// </summary>
internal static class SensoryAudioBundle {
	private const string SentinelClipName = "heartbeat_s1";

	private static readonly Assembly ExecutingAssembly = Assembly.GetExecutingAssembly();
	private static readonly string AssemblyName = ExecutingAssembly.GetName().Name;
	private static readonly string BundleFileName = AssemblyName.ToLowerInvariant() + ".assets";
	private static readonly string EmbeddedResourceName = AssemblyName + ".Assets." + BundleFileName;

	private static readonly EmbeddedBundleHandle Handle = new(
		ExecutingAssembly,
		BundleFileName,
		EmbeddedResourceName,
		SentinelClipName
	);

	private static readonly Dictionary<string, AudioClip> ClipCache = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Looks up an <see cref="AudioClip"/> by its canonical asset name (without file extension).
	/// Returns <c>null</c> on headless servers or when the clip/bundle is unavailable.
	/// </summary>
	public static AudioClip GetClip(string clipName) {
		if (GameManager.IsBatchMode || string.IsNullOrEmpty(clipName)) return null;

		if (ClipCache.TryGetValue(clipName, out AudioClip cached)) {
			return cached;
		}

		AssetBundle bundle = Handle.Load(
			logInfo: msg => SensoryHost.Log?.LogInfo($"[Sensory] {msg}"),
			logWarning: msg => SensoryHost.Log?.LogWarning($"[Sensory] {msg} (falling back to procedural/vanilla)")
		);
		if (bundle == null) {
			return null;
		}

		AudioClip clip = EmbeddedBundleLoader.FindAssetByNames<AudioClip>(bundle, clipName);
		ClipCache[clipName] = clip;
		return clip;
	}

	/// <summary>
	/// Clears cached clip references and unloads the AssetBundle on plugin shutdown if owned by this mod.
	/// </summary>
	public static void Unload() {
		ClipCache.Clear();
		Handle.Unload(unloadAllLoadedObjects: true);
	}
}
