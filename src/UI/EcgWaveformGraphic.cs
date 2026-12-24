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
		/// <summary>Human P-QRS-T cardiac waveform.</summary>
		Human,
		/// <summary>Zrilian biphasic pulse waveform.</summary>
		Zrilian,
		/// <summary>Droid digital bus clock waveform.</summary>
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

		UpdateCalibrationTransition(calibrationPulse);

		float clampedDt = Mathf.Min(dt, 0.08f);
		float prevCursor = _sweepCursor;
		_sweepCursor = (_sweepCursor + clampedDt * SweepSamplesPerSecond) % SampleCount;

		int targetIndex = Mathf.Clamp(Mathf.FloorToInt(_sweepCursor), 0, SampleCount - 1);
		if (targetIndex == _lastWrittenIndex) return;

		int stepsToFill = ComputeStepsToFill(targetIndex);
		float beatsPerSec = ComputeBeatsPerSecond(bpm, flatline, calibrationPulse);
		WriteSweepSamples(targetIndex, stepsToFill, clampedDt / stepsToFill, beatsPerSec, flatline, mode, amplitudeScale, noiseLevel, calibrationPulse);
		ClearEraseGap(targetIndex);

		_lastWrittenIndex = targetIndex;
		if (Mathf.Abs(prevCursor - _sweepCursor) > 1e-6f) {
			SetVerticesDirty();
		}
	}

	/// <summary>Resets beat phase smoothly when transitioning out of a cold-boot calibration square step.</summary>
	private void UpdateCalibrationTransition(bool calibrationPulse) {
		if (_wasCalibrationPulse && !calibrationPulse) {
			// Cue the first live waveform cycle shortly after calibration completes on POST.
			_beatPhase = 0.08f;
		}
		_wasCalibrationPulse = calibrationPulse;
	}

	/// <summary>Computes how many ring-buffer samples lie between the previous write head and <paramref name="targetIndex"/>.</summary>
	private int ComputeStepsToFill(int targetIndex) {
		if (_lastWrittenIndex < 0) return 1;
		int steps = (targetIndex - _lastWrittenIndex + SampleCount) % SampleCount;
		return steps > 0 && steps <= SampleCount ? steps : 1;
	}

	/// <summary>Converts BPM and mode flags into waveform cycles per second.</summary>
	private static float ComputeBeatsPerSecond(float bpm, bool flatline, bool calibrationPulse) {
		if (calibrationPulse) return 1.05f;
		if (flatline || bpm <= 0.5f) return 0f;
		return Mathf.Clamp(bpm, 18f, 240f) / 60f;
	}

	/// <summary>Steps the waveform phase across <paramref name="stepsToFill"/> samples and populates the ring buffer.</summary>
	private void WriteSweepSamples(
		int targetIndex,
		int stepsToFill,
		float dtPerSample,
		float beatsPerSec,
		bool flatline,
		WaveformMode mode,
		float amplitudeScale,
		float noiseLevel,
		bool calibrationPulse
	) {
		for (int s = 1; s <= stepsToFill; s++) {
			int idx = _lastWrittenIndex < 0 ? targetIndex : (_lastWrittenIndex + s) % SampleCount;
			AdvanceBeatPhase(dtPerSample, beatsPerSec, calibrationPulse);
			float wave = SampleWaveDeflection(calibrationPulse, flatline, mode, amplitudeScale, noiseLevel, idx);
			_samples[idx] = Mathf.Clamp(BaselineNormY + wave * AmplitudeNormY, 0.06f, 0.94f);
			_populated[idx] = true;
		}
	}

	/// <summary>Advances the normalised [0, 1] waveform cycle phase for a single sample step.</summary>
	private void AdvanceBeatPhase(float dtPerSample, float beatsPerSec, bool calibrationPulse) {
		if (beatsPerSec <= 0f) return;
		_beatPhase = calibrationPulse
			? Mathf.Min(1f, _beatPhase + dtPerSample * beatsPerSec)
			: (_beatPhase + dtPerSample * beatsPerSec) % 1f;
	}

	/// <summary>Samples the vertical waveform deflection for calibration, flatline, or active species/Droid mode.</summary>
	private float SampleWaveDeflection(
		bool calibrationPulse,
		bool flatline,
		WaveformMode mode,
		float amplitudeScale,
		float noiseLevel,
		int sampleIndex
	) {
		if (calibrationPulse) return SampleCalibrationSquareStep(_beatPhase);
		if (flatline) return 0f;
		return EvaluateWaveform(_beatPhase, mode, amplitudeScale, noiseLevel, sampleIndex);
	}

	/// <summary>Marks <see cref="EraseGapSamples"/> slots ahead of the sweep head as empty for an authentic CRT gap.</summary>
	private void ClearEraseGap(int targetIndex) {
		// Keep a clean blank erase gap immediately ahead of the sweep head.
		for (int g = 1; g <= EraseGapSamples; g++) {
			_populated[(targetIndex + g) % SampleCount] = false;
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
	private static float EvaluateWaveform(float phase, WaveformMode mode, float amplitudeScale, float noiseLevel, int sampleIndex) => mode switch {
		WaveformMode.Robot => EvaluateRobotWaveform(phase, amplitudeScale, noiseLevel, sampleIndex),
		WaveformMode.Zrilian => EvaluateZrilianWaveform(phase),
		_ => EvaluateHumanWaveform(phase)
	};

	/// <summary>Evaluates the Droid digital bus clock pulse with brownout amplitude sag and damage/EMP jitter.</summary>
	private static float EvaluateRobotWaveform(float phase, float amplitudeScale, float noiseLevel, int sampleIndex) {
		// Crisp digital bus clock pulse with optional brownout sag and damage/EMP jitter.
		float baseVal = EvaluateRobotClockPulse(phase) * Mathf.Clamp(amplitudeScale, 0.4f, 1f);
		if (noiseLevel <= 0.01f) return baseVal;
		return baseVal + EvaluateRobotBusJitter(noiseLevel, sampleIndex);
	}

	/// <summary>Evaluates the clean step-function Droid digital bus clock pulse at <paramref name="phase"/>.</summary>
	private static float EvaluateRobotClockPulse(float phase) {
		if (phase >= 0.12f && phase < 0.24f) return 0.72f;
		if (phase >= 0.24f && phase < 0.30f) return -0.22f;
		if (phase >= 0.52f && phase < 0.58f) return 0.36f;
		return 0f;
	}

	/// <summary>Evaluates sparse bipolar Perlin bus-noise spikes for damaged or EMP-hit Droids.</summary>
	private static float EvaluateRobotBusJitter(float noiseLevel, int sampleIndex) {
		float n = Mathf.PerlinNoise(Time.unscaledTime * 31f + sampleIndex * 0.73f, sampleIndex * 1.37f);
		if (n > 0.76f) return (n - 0.76f) * 3.0f * noiseLevel;
		if (n < 0.20f) return -(0.20f - n) * 2.5f * noiseLevel;
		return 0f;
	}

	/// <summary>Evaluates the reptilian Zrilian biphasic cardiac pulse with dead-flat isoelectric baseline.</summary>
	private static float EvaluateZrilianWaveform(float phase) {
		// Reptilian biphasic cardiac pulse with dead-flat isoelectric baseline.
		float p1 = Gaussian(phase, 0.18f, 0.022f) * 0.88f;
		float dip = -Gaussian(phase, 0.23f, 0.015f) * 0.26f;
		float p2 = Gaussian(phase, 0.30f, 0.026f) * 0.52f;
		float tWave = Gaussian(phase, 0.48f, 0.045f) * 0.18f;
		float sum = p1 + dip + p2 + tWave;
		return Mathf.Abs(sum) < 0.008f ? 0f : sum;
	}

	/// <summary>Evaluates the canonical Human P-QRS-T cardiac complex with dead-flat isoelectric baseline.</summary>
	private static float EvaluateHumanWaveform(float phase) {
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
