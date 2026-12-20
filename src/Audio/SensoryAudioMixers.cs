// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Sound;
using Assets.Scripts.UI;
using Assets.Scripts.Util;
using UnityEngine;
using UnityEngine.Audio;

namespace Stationeers.SensoryKit;

/// <summary>
/// Resolves and caches Stationeers' <c>SFX</c>, <c>External</c>, and <c>Occluded</c>
/// <see cref="AudioMixerGroup"/>s so custom audio sources honour volume sliders and occlusion effects.
/// Call <see cref="Reset"/> on world unload to release stale mixer references.
/// </summary>
public static class SensoryAudioMixers {
	private static readonly int SfxMixerHash = Animator.StringToHash("SFX");
	private static readonly int MasterMixerHash = Animator.StringToHash("Master");
	private static readonly int ExternalMixerHash = Animator.StringToHash("External");
	private static readonly int OccludedMixerHash = Animator.StringToHash("Occluded");

	private static bool _resolved;
	private static AudioMixerGroup _sfx;
	private static AudioMixerGroup _external;
	private static AudioMixerGroup _occluded;

	/// <summary>Primary SFX mixer group (falling back to Master or StatusUpdates output).</summary>
	public static AudioMixerGroup Sfx {
		get {
			EnsureResolved();
			return _sfx;
		}
	}

	/// <summary>External world audio mixer group, or <c>null</c> if unavailable.</summary>
	public static AudioMixerGroup External {
		get {
			EnsureResolved();
			return _external;
		}
	}

	/// <summary>Muffled/occluded mixer group (helmet/vacuum/wall occlusion), or <c>null</c> if unavailable.</summary>
	public static AudioMixerGroup Occluded {
		get {
			EnsureResolved();
			return _occluded;
		}
	}

	/// <summary>
	/// Resolves the mixer groups from <see cref="AudioManager"/> if not already cached.
	/// Returns <c>true</c> once <see cref="Sfx"/> is available.
	/// </summary>
	public static bool EnsureResolved() {
		if (GameManager.IsBatchMode) return false;
		if (_resolved && _sfx != null) return true;

		AudioManager audioMgr = Singleton<AudioManager>.Instance;
		if (audioMgr != null && audioMgr.MixerGroups != null) {
			if (!audioMgr.MixerGroups.TryGetValue(SfxMixerHash, out _sfx)) {
				audioMgr.MixerGroups.TryGetValue(MasterMixerHash, out _sfx);
			}
			audioMgr.MixerGroups.TryGetValue(ExternalMixerHash, out _external);
			audioMgr.MixerGroups.TryGetValue(OccludedMixerHash, out _occluded);
		}
		if (_sfx == null && StatusUpdates.Instance != null && StatusUpdates.Instance.Audio != null) {
			_sfx = StatusUpdates.Instance.Audio.outputAudioMixerGroup;
		}

		_resolved = _sfx != null;
		return _resolved;
	}

	/// <summary>
	/// Clears cached mixer group references on world unload or plugin shutdown.
	/// </summary>
	public static void Reset() {
		_resolved = false;
		_sfx = null;
		_external = null;
		_occluded = null;
	}
}
