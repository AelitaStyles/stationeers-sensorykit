// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

using Stationeers.SensoryKit;

namespace Stationeers.SensoryKit.Tests;

public sealed class SensoryAudioCodecTests {
	[Theory]
	[InlineData(0.5f, 0, 0.5f)]
	[InlineData(1.0f, 128, 1.0019608f)]
	[InlineData(1.5f, 255, 1.5f)]
	public void PitchQuantisation_RoundTripsWithinHalfByteStep(float input, byte expectedByte, float expectedDecoded) {
		byte encoded = SensoryAudioCodec.EncodePitch(input);
		Assert.Equal(expectedByte, encoded);

		float decoded = SensoryAudioCodec.DecodePitch(encoded);
		Assert.Equal(expectedDecoded, decoded, precision: 4);
		Assert.InRange(decoded, input - 0.004f, input + 0.004f);
	}

	[Fact]
	public void PitchQuantisation_ClampsOutOfRangeValues() {
		Assert.Equal(0, SensoryAudioCodec.EncodePitch(-10f));
		Assert.Equal(0, SensoryAudioCodec.EncodePitch(0.1f));
		Assert.Equal(255, SensoryAudioCodec.EncodePitch(2.5f));
		Assert.Equal(0.5f, SensoryAudioCodec.DecodePitch(0), precision: 5);
		Assert.Equal(1.5f, SensoryAudioCodec.DecodePitch(255), precision: 5);
	}

	[Theory]
	[InlineData(0.0f, 0)]
	[InlineData(0.5f, 128)]
	[InlineData(1.0f, 255)]
	public void VolumeQuantisation_RoundTripsWithinHalfByteStep(float input, byte expectedByte) {
		byte encoded = SensoryAudioCodec.EncodeVolume(input);
		Assert.Equal(expectedByte, encoded);

		float decoded = SensoryAudioCodec.DecodeVolume(encoded);
		Assert.InRange(decoded, input - 0.004f, input + 0.004f);
	}

	[Fact]
	public void VolumeQuantisation_ClampsOutOfRangeValues() {
		Assert.Equal(0, SensoryAudioCodec.EncodeVolume(-0.5f));
		Assert.Equal(255, SensoryAudioCodec.EncodeVolume(4.0f));
		Assert.Equal(0f, SensoryAudioCodec.DecodeVolume(0), precision: 5);
		Assert.Equal(1f, SensoryAudioCodec.DecodeVolume(255), precision: 5);
	}

	[Fact]
	public void PitchAndVolumeQuantisation_HandleNaNSafely() {
		Assert.Equal(128, SensoryAudioCodec.EncodePitch(float.NaN));
		Assert.Equal(0, SensoryAudioCodec.EncodeVolume(float.NaN));
	}

	[Theory]
	[InlineData(0, SensoryCueKind.None)]
	[InlineData(1, SensoryCueKind.DryCough)]
	[InlineData(6, SensoryCueKind.DroidFault)]
	[InlineData(7, SensoryCueKind.None)]
	[InlineData(255, SensoryCueKind.None)]
	public void DecodeCueKind_ClampsUnknownWireValuesToNone(byte raw, SensoryCueKind expected) {
		Assert.Equal(expected, SensoryAudioCodec.DecodeCueKind(raw));
	}
}
