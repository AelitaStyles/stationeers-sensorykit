// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using LaunchPadBooster;
using Stationeers.ModKit;

namespace Stationeers.SensoryKit;

/// <summary>
/// Entry point wiring the sensory kit into a consuming mod: configuration, networking, lifecycle
/// callbacks, and the persistent <see cref="SensoryFeedbackController"/>. Because the kit compiles into
/// each mod's assembly, every mod owns an independent copy of this static state.
/// </summary>
public static class SensoryHost {
	private static readonly string AssemblyOwnerName = Assembly.GetExecutingAssembly().GetName().Name;

	private static Func<bool> _shouldYield;
	private static volatile bool _yielded;
	private static volatile bool _assembliesDirty;
	private static bool _subscribedAssemblyLoad;

	/// <summary>Assembly name of the consuming mod, used to disambiguate Unity host objects.</summary>
	internal static string OwnerName => AssemblyOwnerName;

	/// <summary>Log source of the consuming mod.</summary>
	internal static ManualLogSource Log { get; private set; }

	/// <summary>
	/// <c>true</c> when another mod owns the status-effect audio and visuals, so this copy of the kit stays idle.
	/// May be read from any thread.
	/// </summary>
	internal static bool IsYielded => _yielded;

	/// <summary>
	/// Binds the sensory config, registers lifecycle callbacks and network messages, and starts the feedback host.
	/// Call once from the plugin's <c>Awake</c>, after <paramref name="lifecycle"/> has been cleared.
	/// </summary>
	/// <param name="log">The consuming mod's log source.</param>
	/// <param name="config">The consuming mod's config file.</param>
	/// <param name="lifecycle">The consuming mod's lifecycle registry.</param>
	/// <param name="mod">The consuming mod's LaunchPadBooster instance.</param>
	/// <param name="shouldYield">
	/// Optional probe returning <c>true</c> when a companion mod owns the status effects. It is
	/// re-evaluated at start-up, whenever new assemblies load, and on every world unload, so load order never matters.
	/// </param>
	public static void Initialise(
		ManualLogSource log,
		ConfigFile config,
		ModLifecycle lifecycle,
		Mod mod,
		Func<bool> shouldYield = null
	) {
		Log = log;
		_shouldYield = shouldYield;
		_yielded = false;
		_assembliesDirty = shouldYield != null;

		if (shouldYield != null && !_subscribedAssemblyLoad) {
			AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
			_subscribedAssemblyLoad = true;
		}

		RefreshYieldIfNeeded();

		SensoryConfig.Bind(config);
		SensoryNetwork.Register(mod);

		lifecycle.OnClearWorld(ClearSessionState);
		lifecycle.OnShutdown(Shutdown);

		SensoryFeedbackController.EnsureInitialised();
	}

	/// <summary>
	/// Re-evaluates the yield probe only when a new assembly has loaded since the previous check.
	/// Zero-allocation on the fast path; a positive result is latched for the rest of the session.
	/// </summary>
	internal static bool RefreshYieldIfNeeded() {
		if (_yielded) return true;
		if (_shouldYield == null || !_assembliesDirty) return false;

		_assembliesDirty = false;
		try {
			if (!_shouldYield()) return false;
			_yielded = true;
			UnsubscribeAssemblyLoad();
			Log?.LogInfo("[Sensory] Another mod owns status-effect audio and visuals; yielding.");
			return true;
		} catch (Exception ex) {
			Log?.LogWarning($"[Sensory] Yield probe failed: {ex.Message}");
			return false;
		}
	}

	/// <summary>
	/// Flags the yield probe for re-evaluation when a new assembly loads after this plugin's <c>Awake</c>.
	/// </summary>
	private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args) {
		_assembliesDirty = true;
	}

	/// <summary>
	/// Unsubscribes the <see cref="AppDomain.AssemblyLoad"/> listener when no longer needed.
	/// </summary>
	private static void UnsubscribeAssemblyLoad() {
		if (!_subscribedAssemblyLoad) return;
		AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
		_subscribedAssemblyLoad = false;
	}

	/// <summary>
	/// Resets per-session sensory state when a world unloads.
	/// </summary>
	private static void ClearSessionState() {
		if (_shouldYield != null && !_yielded) {
			_assembliesDirty = true;
			RefreshYieldIfNeeded();
		}
		SensoryFeedbackController.ClearSessionState();
		SensoryAudioMixers.Reset();
	}

	/// <summary>
	/// Releases sensory resources and config references on plugin teardown.
	/// </summary>
	private static void Shutdown() {
		UnsubscribeAssemblyLoad();
		SensoryFeedbackController.Shutdown();
		SensoryAudioMixers.Reset();
		SensoryConfig.Reset();
		_shouldYield = null;
		_yielded = false;
		_assembliesDirty = false;
		Log = null;
	}
}
