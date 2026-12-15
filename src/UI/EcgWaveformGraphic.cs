// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;
using UnityEngine.UI;

namespace Stationeers.SensoryKit;

/// <summary>
/// Vector <see cref="MaskableGraphic"/> oscilloscope that renders a crisp, resolution-independent
/// sweeping ECG trace (Human P-QRS-T, Zrilian biphasic pulse, or Droid digital bus clock) with
/// trailing phosphor fade and a bright leading sweep dot.
/// </summary>
internal sealed class EcgWaveformGraphic : MaskableGraphic {
	/// <summary>Waveform profile rendered by <see cref="EcgWaveformGraphic"/>.</summary>
	public enum WaveformMode : byte {
		Human,
		Zrilian,
		Robot
	}

	private const int SampleCount = 180;
	private const int EraseGapSamples = 14;
	private const float SweepSamplesPerSecond = 82f;
	private const float BaselineNormY = 0.34f;
	private const float AmplitudeNormY = 0.50f;
	private const float StrokeHalfWidth = 0.95f;
	private const float LeadDotRadius = 2.6f;

	private readonly float[] _samples = new float[SampleCount];
	private readonly bool[] _populated = new bool[SampleCount];

	private float _sweepCursor;
	private int _lastWrittenIndex = -1;
	private float _beatPhase;
	private bool _wasCalibrationPulse;

	/// <summary>Clears the oscilloscope trace back to empty.</summary>
	public void ClearTrace() {
		for (int i = 0; i < SampleCount; i++) {
			_samples[i] = BaselineNormY;
			_populated[i] = false;
		}
		_sweepCursor = 0f;
		_lastWrittenIndex = -1;
		_beatPhase = 0f;
		_wasCalibrationPulse = false;
		SetVerticesDirty();
	}

	/// <summary>
	/// Advances the sweep cursor by <paramref name="dt"/> seconds at the given <paramref name="bpm"/>
	/// and <paramref name="mode"/>, writing new samples into the ring buffer. Supports optional
	/// <paramref name="amplitudeScale"/> (e.g. Droid brownout sag), <paramref name="noiseLevel"/>
	/// (e.g. Droid bus jitter on damage/EMP), and <paramref name="calibrationPulse"/> (1 mV square-wave
	/// self-test step during cold boot).
	/// </summary>
	public void Tick(
		float dt,
		float bpm,
		bool flatline,
		WaveformMode mode,
		float amplitudeScale = 1f,
		float noiseLevel = 0f,
		bool calibrationPulse = false
	) {
		if (dt <= 0f) return;

		if (_wasCalibrationPulse && !calibrationPulse) {
			// Cue the first live waveform cycle shortly after calibration completes on POST.
			_beatPhase = 0.08f;
		}
		_wasCalibrationPulse = calibrationPulse;

		float clampedDt = Mathf.Min(dt, 0.08f);
		float prevCursor = _sweepCursor;
		float step = clampedDt * SweepSamplesPerSecond;
		_sweepCursor = (_sweepCursor + step) % SampleCount;

		int targetIndex = Mathf.Clamp(Mathf.FloorToInt(_sweepCursor), 0, SampleCount - 1);
		if (targetIndex == _lastWrittenIndex) return;

		int stepsToFill = _lastWrittenIndex < 0
			? 1
			: (targetIndex - _lastWrittenIndex + SampleCount) % SampleCount;
		if (stepsToFill <= 0 || stepsToFill > SampleCount) {
			stepsToFill = 1;
		}

		float beatsPerSec = calibrationPulse
			? 1.05f
			: (flatline || bpm <= 0.5f ? 0f : Mathf.Clamp(bpm, 18f, 240f) / 60f);
		float dtPerSample = clampedDt / stepsToFill;

		for (int s = 1; s <= stepsToFill; s++) {
			int idx = _lastWrittenIndex < 0
				? targetIndex
				: (_lastWrittenIndex + s) % SampleCount;

			if (beatsPerSec > 0f) {
				_beatPhase = calibrationPulse
					? Mathf.Min(1f, _beatPhase + dtPerSample * beatsPerSec)
					: (_beatPhase + dtPerSample * beatsPerSec) % 1f;
			}

			float wave = calibrationPulse
				? SampleCalibrationSquareStep(_beatPhase)
				: flatline
					? 0f
					: EvaluateWaveform(_beatPhase, mode, amplitudeScale, noiseLevel, idx);
			_samples[idx] = Mathf.Clamp(BaselineNormY + wave * AmplitudeNormY, 0.06f, 0.94f);
			_populated[idx] = true;
		}

		// Keep a clean blank erase gap immediately ahead of the sweep head.
		for (int g = 1; g <= EraseGapSamples; g++) {
			_populated[(targetIndex + g) % SampleCount] = false;
		}

		_lastWrittenIndex = targetIndex;
		if (prevCursor != _sweepCursor) {
			SetVerticesDirty();
		}
	}

	/// <inheritdoc />
	protected override void OnPopulateMesh(VertexHelper vh) {
		vh.Clear();
		if (_lastWrittenIndex < 0) return;

		Rect r = GetPixelAdjustedRect();
		if (r.width <= 2f || r.height <= 2f) return;

		Color baseColor = color;
		float dx = r.width / (SampleCount - 1);

		for (int i = 0; i < SampleCount - 1; i++) {
			if (!_populated[i] || !_populated[i + 1]) continue;

			// Age in samples behind the sweep head (0 = newest at head, SampleCount-1 = oldest).
			int age0 = (_lastWrittenIndex - i + SampleCount) % SampleCount;
			int age1 = (_lastWrittenIndex - (i + 1) + SampleCount) % SampleCount;
			if (age0 < age1) {
				// Do not bridge across the sweep head wrap boundary.
				continue;
			}

			float alpha0 = ComputeTrailAlpha(age0);
			float alpha1 = ComputeTrailAlpha(age1);

			Vector2 p0 = new(r.xMin + i * dx, r.yMin + _samples[i] * r.height);
			Vector2 p1 = new(r.xMin + (i + 1) * dx, r.yMin + _samples[i + 1] * r.height);

			Color32 c0 = ToColor32(baseColor, alpha0);
			Color32 c1 = ToColor32(baseColor, alpha1);
			AddSegment(vh, p0, p1, StrokeHalfWidth, c0, c1);
		}

		// Bright phosphor leading dot at the active sweep head.
		if (_populated[_lastWrittenIndex]) {
			Vector2 head = new(
				r.xMin + _lastWrittenIndex * dx,
				r.yMin + _samples[_lastWrittenIndex] * r.height
			);
			Color brightHead = Color.Lerp(baseColor, Color.white, 0.55f);
			AddDisc(vh, head, LeadDotRadius, ToColor32(brightHead, 1f));
		}
	}

	/// <summary>Computes phosphor fade alpha from sample age behind the active sweep head.</summary>
	private static float ComputeTrailAlpha(int ageSamples) {
		float t = Mathf.Clamp01((float)ageSamples / (SampleCount - EraseGapSamples));
		return Mathf.Lerp(1f, 0.16f, t * t);
	}

	/// <summary>Evaluates a 1 mV square-wave oscilloscope reference pulse during cold-boot self-test.</summary>
	private static float SampleCalibrationSquareStep(float phase) =>
		phase >= 0.52f && phase <= 0.84f ? 0.72f : 0f;

	/// <summary>Evaluates the normalised waveform deflection at <paramref name="phase"/> for <paramref name="mode"/>.</summary>
	private static float EvaluateWaveform(float phase, WaveformMode mode, float amplitudeScale, float noiseLevel, int sampleIndex) {
		if (mode == WaveformMode.Robot) {
			// Crisp digital bus clock pulse with optional brownout sag and damage/EMP jitter.
			float baseVal = 0f;
			if (phase >= 0.12f && phase < 0.24f) baseVal = 0.72f;
			else if (phase >= 0.24f && phase < 0.30f) baseVal = -0.22f;
			else if (phase >= 0.52f && phase < 0.58f) baseVal = 0.36f;

			baseVal *= Mathf.Clamp(amplitudeScale, 0.4f, 1f);
			if (noiseLevel > 0.01f) {
				float n = Mathf.PerlinNoise(Time.unscaledTime * 31f + sampleIndex * 0.73f, sampleIndex * 1.37f);
				if (n > 0.76f) {
					baseVal += (n - 0.76f) * 3.0f * noiseLevel;
				} else if (n < 0.20f) {
					baseVal -= (0.20f - n) * 2.5f * noiseLevel;
				}
			}
			return baseVal;
		}

		if (mode == WaveformMode.Zrilian) {
			// Reptilian biphasic cardiac pulse with dead-flat isoelectric baseline.
			float p1 = Gaussian(phase, 0.18f, 0.022f) * 0.88f;
			float dip = -Gaussian(phase, 0.23f, 0.015f) * 0.26f;
			float p2 = Gaussian(phase, 0.30f, 0.026f) * 0.52f;
			float tWave = Gaussian(phase, 0.48f, 0.045f) * 0.18f;
			float sum = p1 + dip + p2 + tWave;
			return Mathf.Abs(sum) < 0.008f ? 0f : sum;
		}

		// Canonical Human P-QRS-T complex with dead-flat isoelectric baseline.
		float pWave = Gaussian(phase, 0.13f, 0.024f) * 0.16f;
		float qDip = -Gaussian(phase, 0.225f, 0.009f) * 0.18f;
		float rPeak = Gaussian(phase, 0.255f, 0.011f) * 1.00f;
		float sDip = -Gaussian(phase, 0.285f, 0.011f) * 0.32f;
		float tHuman = Gaussian(phase, 0.44f, 0.038f) * 0.24f;
		float total = pWave + qDip + rPeak + sDip + tHuman;
		return Mathf.Abs(total) < 0.008f ? 0f : total;
	}

	/// <summary>Evaluates a unit-peak Gaussian curve centred at <paramref name="centre"/>.</summary>
	private static float Gaussian(float x, float centre, float sigma) {
		float d = (x - centre) / sigma;
		return Mathf.Exp(-0.5f * d * d);
	}

	/// <summary>Appends a line segment quad with per-endpoint phosphor colours to <paramref name="vh"/>.</summary>
	private static void AddSegment(VertexHelper vh, Vector2 p0, Vector2 p1, float halfWidth, Color32 c0, Color32 c1) {
		Vector2 dir = p1 - p0;
		float len = dir.magnitude;
		if (len < 0.001f) return;

		Vector2 perp = new(-dir.y / len * halfWidth, dir.x / len * halfWidth);
		int baseIdx = vh.currentVertCount;

		UIVertex v = UIVertex.simpleVert;
		v.color = c0;
		v.position = p0 - perp;
		vh.AddVert(v);
		v.position = p0 + perp;
		vh.AddVert(v);

		v.color = c1;
		v.position = p1 + perp;
		vh.AddVert(v);
		v.position = p1 - perp;
		vh.AddVert(v);

		vh.AddTriangle(baseIdx, baseIdx + 1, baseIdx + 2);
		vh.AddTriangle(baseIdx, baseIdx + 2, baseIdx + 3);
	}

	/// <summary>Appends a filled triangle-fan disc for the leading sweep phosphor dot.</summary>
	private static void AddDisc(VertexHelper vh, Vector2 centre, float radius, Color32 col) {
		const int segments = 10;
		int centreIdx = vh.currentVertCount;
		UIVertex v = UIVertex.simpleVert;
		v.color = col;
		v.position = centre;
		vh.AddVert(v);

		for (int i = 0; i <= segments; i++) {
			float angle = (Mathf.PI * 2f * i) / segments;
			v.position = new Vector2(centre.x + Mathf.Cos(angle) * radius, centre.y + Mathf.Sin(angle) * radius);
			vh.AddVert(v);
			if (i > 0) {
				vh.AddTriangle(centreIdx, centreIdx + i, centreIdx + i + 1);
			}
		}
	}

	/// <summary>Converts a <see cref="Color"/> to <see cref="Color32"/> with <paramref name="alphaMultiplier"/> applied.</summary>
	private static Color32 ToColor32(Color c, float alphaMultiplier) {
		return new Color32(
			(byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
			(byte)Mathf.Clamp(Mathf.RoundToInt(c.a * alphaMultiplier * 255f), 0, 255)
		);
	}
}
