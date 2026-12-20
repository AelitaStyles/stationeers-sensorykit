// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;

namespace Stationeers.SensoryKit;

/// <summary>
/// Generates lightweight procedural <see cref="AudioClip"/> assets via <see cref="AudioClip.Create"/>
/// for Geiger radiation clicks, opt-in concussion tinnitus, and fallback heartbeat thumps.
/// </summary>
internal static class SensoryProceduralAudio {
	internal const int SampleRate = 44100;

	/// <summary>
	/// Generates raw PCM samples for a crisp ~2.5 ms band-limited Geiger-Müller click.
	/// </summary>
	internal static float[] GenerateGeigerClickSamples() {
		int len = (int)(SampleRate * 0.0025f);
		float[] data = new float[len];
		System.Random rng = new(4219);
		for (int i = 0; i < len; i++) {
			float u = i / (float)len;
			float env = Mathf.Exp(-6.5f * u);
			float ring = Mathf.Sin(2f * Mathf.PI * 3400f * (i / (float)SampleRate));
			float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
			data[i] = (0.65f * ring + 0.35f * noise) * env * 0.85f;
		}
		return data;
	}

	/// <summary>
	/// Creates a crisp ~2 ms band-limited Geiger-Müller click one-shot clip.
	/// </summary>
	public static AudioClip CreateGeigerClick() => CreateMonoClip("SensoryKit_Proc_GeigerClick", GenerateGeigerClickSamples());

	/// <summary>
	/// Generates raw PCM samples for a click-free 1.0 s dual-sine ~3.92 kHz tinnitus loop.
	/// </summary>
	internal static float[] GenerateTinnitusLoopSamples() {
		// Exact 1.0 second loop with integer cycle counts so loop wrap is click-free.
		int len = SampleRate;
		float[] data = new float[len];
		for (int i = 0; i < len; i++) {
			float t = i / (float)SampleRate;
			float s = 0.75f * Mathf.Sin(2f * Mathf.PI * 3920f * t)
				+ 0.25f * Mathf.Sin(2f * Mathf.PI * 3932f * t);
			data[i] = s * 0.20f;
		}
		return data;
	}

	/// <summary>
	/// Creates a click-free looping dual-sine ~3.92 kHz tinnitus clip for opt-in concussion audio.
	/// </summary>
	public static AudioClip CreateTinnitusLoop() => CreateMonoClip("SensoryKit_Proc_TinnitusLoop", GenerateTinnitusLoopSamples());

	/// <summary>
	/// Generates raw PCM samples for the fallback S1 ("lub") heartbeat thump.
	/// </summary>
	internal static float[] GenerateFallbackHeartbeatS1Samples() => GenerateHeartbeatThumpSamples(62f, 34f, 0.14f, 0.85f);

	/// <summary>
	/// Generates raw PCM samples for the fallback S2 ("dub") heartbeat thump.
	/// </summary>
	internal static float[] GenerateFallbackHeartbeatS2Samples() => GenerateHeartbeatThumpSamples(54f, 30f, 0.11f, 0.62f);

	/// <summary>
	/// Creates a damped low-frequency fallback S1 ("lub") heartbeat thump when embedded audio is absent.
	/// </summary>
	public static AudioClip CreateFallbackHeartbeatS1() => CreateHeartbeatThump("SensoryKit_Proc_HeartbeatS1", 62f, 34f, 0.14f, 0.85f);

	/// <summary>
	/// Creates a damped low-frequency fallback S2 ("dub") heartbeat thump when embedded audio is absent.
	/// </summary>
	public static AudioClip CreateFallbackHeartbeatS2() => CreateHeartbeatThump("SensoryKit_Proc_HeartbeatS2", 54f, 30f, 0.11f, 0.62f);

	/// <summary>
	/// Synthesises raw PCM samples for a single low-pass filtered damped thump.
	/// </summary>
	internal static float[] GenerateHeartbeatThumpSamples(float f0, float f1, float durSeconds, float amp) {
		int len = (int)(SampleRate * durSeconds);
		float[] data = new float[len];
		float phase = 0f;
		float rc = 1f / (2f * Mathf.PI * 180f);
		float dt = 1f / SampleRate;
		float alpha = dt / (rc + dt);
		float y = 0f;

		for (int i = 0; i < len; i++) {
			float u = i / (float)len;
			float env = Mathf.Sin(Mathf.Min(1f, u * 5f) * Mathf.PI * 0.5f) * Mathf.Exp(-5.2f * u);
			float freq = Mathf.Lerp(f0, f1, u);
			phase += 2f * Mathf.PI * freq / SampleRate;
			float x = (Mathf.Sin(phase) + 0.32f * Mathf.Sin(2f * phase)) * env * amp;
			y += alpha * (x - y);
			data[i] = Mathf.Clamp(y * 1.4f, -1f, 1f);
		}
		return data;
	}

	/// <summary>
	/// Synthesises a single low-pass filtered damped thump <see cref="AudioClip"/>.
	/// </summary>
	private static AudioClip CreateHeartbeatThump(string name, float f0, float f1, float durSeconds, float amp) =>
		CreateMonoClip(name, GenerateHeartbeatThumpSamples(f0, f1, durSeconds, amp));

	/// <summary>
	/// Generates raw PCM samples for a two-tone VHF/suit-radio incoming message beep (1760 Hz -> 2349 Hz + squelch tail).
	/// </summary>
	internal static float[] GenerateCommsIncomingBeepSamples() {
		const float duration = 0.195f;
		int len = (int)(SampleRate * duration);
		float[] data = new float[len];
		System.Random rng = new(7319);
		float lp = 0f;
		float hpPrev = 0f;
		float hpOut = 0f;

		for (int i = 0; i < len; i++) {
			float t = i / (float)SampleRate;
			float squelchNoise = StepPassbandNoise(rng, ref lp, ref hpPrev, ref hpOut);

			float sample = 0f;
			// Brief 14 ms VHF squelch-open click + carrier floor
			if (t < 0.014f) {
				sample += squelchNoise * 0.22f * Mathf.Sin((t / 0.014f) * Mathf.PI);
			} else if (t < 0.156f) {
				sample += squelchNoise * 0.03f;
			}

			// Pip 1: 1760 Hz (0.012 .. 0.066 s)
			if (t >= 0.012f && t <= 0.066f) {
				float env = SmoothGate(t, 0.012f, 0.066f, 0.005f, 0.008f);
				float tone = Mathf.Sin(2f * Mathf.PI * 1760f * t) + 0.08f * Mathf.Sin(2f * Mathf.PI * 3520f * t);
				sample += tone * env * 0.62f;
			}

			// Pip 2: 2349.3 Hz (0.084 .. 0.154 s)
			if (t >= 0.084f && t <= 0.154f) {
				float env = SmoothGate(t, 0.084f, 0.154f, 0.005f, 0.018f);
				float tone = Mathf.Sin(2f * Mathf.PI * 2349.3f * t) + 0.07f * Mathf.Sin(2f * Mathf.PI * 4698.6f * t);
				sample += tone * env * 0.72f;
			}

			// 32 ms VHF squelch-close tail (0.154 .. 0.190 s)
			if (t >= 0.154f && t <= 0.190f) {
				float u = (t - 0.154f) / 0.036f;
				sample += squelchNoise * 0.26f * Mathf.Exp(-4.2f * u) * (1f - u);
			}

			data[i] = Mathf.Clamp(sample, -1f, 1f);
		}

		return data;
	}

	/// <summary>
	/// Creates a crisp two-tone VHF/suit-radio incoming message beep (1760 Hz -> 2349 Hz + subtle squelch tail).
	/// </summary>
	public static AudioClip CreateCommsIncomingBeep() =>
		CreateMonoClip("SensoryKit_Proc_CommsRxBeep", GenerateCommsIncomingBeepSamples());

	/// <summary>
	/// Generates raw PCM samples for a single-pip NASA Quindar / PTT release tone (2475 Hz + squelch click).
	/// </summary>
	internal static float[] GenerateCommsTransmitPipSamples() {
		const float duration = 0.092f;
		int len = (int)(SampleRate * duration);
		float[] data = new float[len];
		System.Random rng = new(9187);
		float lp = 0f;
		float hpPrev = 0f;
		float hpOut = 0f;

		for (int i = 0; i < len; i++) {
			float t = i / (float)SampleRate;
			float squelchNoise = StepPassbandNoise(rng, ref lp, ref hpPrev, ref hpOut);

			float sample = 0f;
			if (t <= 0.058f) {
				float env = SmoothGate(t, 0f, 0.058f, 0.004f, 0.010f);
				sample += Mathf.Sin(2f * Mathf.PI * 2475f * t) * env * 0.54f + squelchNoise * 0.025f;
			}
			if (t >= 0.056f && t <= 0.088f) {
				float u = (t - 0.056f) / 0.032f;
				sample += squelchNoise * 0.24f * Mathf.Exp(-4.5f * u) * (1f - u);
			}

			data[i] = Mathf.Clamp(sample, -1f, 1f);
		}

		return data;
	}

	/// <summary>
	/// Creates a subtle single-pip NASA Quindar / PTT release tone (2475 Hz + squelch click) for outgoing transmissions.
	/// </summary>
	public static AudioClip CreateCommsTransmitPip() =>
		CreateMonoClip("SensoryKit_Proc_CommsTxPip", GenerateCommsTransmitPipSamples());

	/// <summary>
	/// Wraps a mono PCM sample buffer in a non-streaming <see cref="AudioClip"/> at <see cref="SampleRate"/>.
	/// </summary>
	private static AudioClip CreateMonoClip(string name, float[] data) {
		AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, stream: false);
		clip.SetData(data, 0);
		return clip;
	}

	/// <summary>
	/// Steps a simple walkie-talkie (~1.2–3.6 kHz) band-pass filter on deterministic white noise.
	/// </summary>
	private static float StepPassbandNoise(System.Random rng, ref float lp, ref float hpPrev, ref float hpOut) {
		float rawNoise = (float)(rng.NextDouble() * 2.0 - 1.0);
		lp += 0.36f * (rawNoise - lp);
		hpOut = 0.86f * (hpOut + lp - hpPrev);
		hpPrev = lp;
		return hpOut;
	}

	/// <summary>
	/// Evaluates a raised-cosine attack/release envelope over [<paramref name="tStart"/>, <paramref name="tEnd"/>].
	/// </summary>
	private static float SmoothGate(float t, float tStart, float tEnd, float attack, float release) {
		if (t <= tStart || t >= tEnd) return 0f;
		if (t < tStart + attack) {
			return 0.5f * (1f - Mathf.Cos(Mathf.PI * ((t - tStart) / attack)));
		}
		if (t > tEnd - release) {
			return 0.5f * (1f + Mathf.Cos(Mathf.PI * ((t - (tEnd - release)) / release)));
		}
		return 1f;
	}
}
