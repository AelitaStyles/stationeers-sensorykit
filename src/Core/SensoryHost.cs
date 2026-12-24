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
	private static readonly object YieldGate = new();

	private static Func<bool> _shouldYield;
	private static AssemblyProbe _yieldAssemblyProbe;
	private static volatile bool _initialised;
	private static volatile bool _yielded;

	/// <summary>Assembly name of the consuming mod, used to disambiguate Unity host objects.</summary>
	internal static string OwnerName => AssemblyOwnerName;

	/// <summary>Log source of the consuming mod.</summary>
	internal static ManualLogSource Log { get; private set; }

	/// <summary>
	/// <c>true</c> after <see cref="Initialise"/> has been called and before <see cref="Shutdown"/>.
	/// Prevents unused copies of the kit compiled into non-sensory mods from running patches.
	/// </summary>
	internal static bool IsInitialised => _initialised;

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
		lock (YieldGate) {
			_yieldAssemblyProbe?.Dispose();
			_shouldYield = shouldYield;
			_yielded = false;
			_yieldAssemblyProbe = shouldYield != null ? new AssemblyProbe() : null;
		}
		_initialised = true;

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

		Func<bool> probe;
		AssemblyProbe assemblyProbe;
		lock (YieldGate) {
			if (_yielded) return true;
			probe = _shouldYield;
			assemblyProbe = _yieldAssemblyProbe;
		}
		if (probe == null || assemblyProbe == null || !assemblyProbe.ShouldProbe()) return false;

		try {
			if (!probe()) return false;
			lock (YieldGate) {
				_yielded = true;
				_yieldAssemblyProbe?.Dispose();
				_yieldAssemblyProbe = null;
			}
			Log?.LogInfo("[Sensory] Another mod owns status-effect audio and visuals; yielding.");
			return true;
		} catch (Exception ex) {
			Log?.LogWarning($"[Sensory] Yield probe failed: {ex.Message}");
			return false;
		}
	}

	/// <summary>
	/// Resets per-session sensory state when a world unloads.
	/// </summary>
	private static void ClearSessionState() {
		lock (YieldGate) {
			if (!_yielded) {
				_yieldAssemblyProbe?.Reset();
			}
		}
		RefreshYieldIfNeeded();
		SensoryFeedbackController.ClearSessionState();
		SensoryAudioMixers.Reset();
	}

	/// <summary>
	/// Releases sensory resources and config references on plugin teardown.
	/// </summary>
	private static void Shutdown() {
		_initialised = false;
		lock (YieldGate) {
			_yieldAssemblyProbe?.Dispose();
			_yieldAssemblyProbe = null;
			_shouldYield = null;
			_yielded = false;
		}
		SensoryFeedbackController.Shutdown();
		SensoryAudioMixers.Reset();
		SensoryConfig.Reset();
		Log = null;
	}
}
