using qua3osu.Osu;
using qua3osu.Tests;
using Quaver.API.Enums;

namespace qua3osu.Tests;

public class QuaConverterTests
{
    [Fact]
    public void Convert_AppliesOptionsAndOffset()
    {
        var qua = TestHelpers.CreateQua();
        var options = new ConvertOptions(
            OverallDifficulty: 7.5,
            HpDrainRate: 6.25,
            Volume: 42,
            Creator: "New Creator",
            SampleSet: "drum",
            AudioOffset: -23,
            ScrollVelocity: ScrollVelocityMode.Compensated);

        var map = QuaConverter.Convert(qua, options);

        Assert.Equal("Drum", map.GeneralSection.SampleSet);
        Assert.Equal("song.ogg", map.GeneralSection.AudioFilename);
        Assert.Equal(977, map.GeneralSection.PreviewTime);
        Assert.Equal(4, map.DifficultySection.CircleSize);
        Assert.Equal(3, map.GeneralSection.Mode);
        Assert.Equal(7.5, map.DifficultySection.OverallDifficulty);
        Assert.Equal(6.25, map.DifficultySection.HpDrainRate);
        Assert.Equal("New Creator", map.MetadataSection.Creator);
        Assert.Equal("Test Song", map.MetadataSection.Title);
        Assert.Equal("Test Artist", map.MetadataSection.Artist);
        Assert.Equal("Hard", map.MetadataSection.Version);
        Assert.Equal(277, Assert.Single(map.EditorSection.Bookmarks));
    }

    [Fact]
    public void Convert_MapsHitObjectsAndLongNotes()
    {
        var map = QuaConverter.Convert(TestHelpers.CreateQua(), TestHelpers.CreateOptions());

        Assert.Equal(2, map.HitObjectsSection.HitObjects.Count);

        var note = map.HitObjectsSection.HitObjects[0];
        Assert.Equal(64, note.XPosition);
        Assert.Equal(77, note.Time);
        Assert.False(note.IsLongNote);
        Assert.Equal("64,192,77,1,0,0:0:0:0:", note.ToString());

        var longNote = map.HitObjectsSection.HitObjects[1];
        Assert.Equal(448, longNote.XPosition);
        Assert.Equal(177, longNote.Time);
        Assert.Equal(477, longNote.EndTime);
        Assert.True(longNote.IsLongNote);
        Assert.Equal("448,192,177,128,0,477:0:0:0:0:", longNote.ToString());
    }

    [Fact]
    public void Convert_ShiftsTimingPointsAndSetsVolume()
    {
        var map = QuaConverter.Convert(TestHelpers.CreateQua(), TestHelpers.CreateOptions());

        Assert.Equal(2, map.TimingPointsSection.TimingPoints.Count);

        var bpmPoint = map.TimingPointsSection.TimingPoints[0];
        Assert.Equal(77, bpmPoint.Time);
        Assert.Equal(500, bpmPoint.BeatLength);
        Assert.Equal(1, bpmPoint.Uninherited);
        Assert.Equal(20, bpmPoint.Volume);

        var svPoint = map.TimingPointsSection.TimingPoints[1];
        Assert.Equal(477, svPoint.Time);
        Assert.Equal(-50, svPoint.BeatLength);
        Assert.Equal(0, svPoint.Uninherited);
        Assert.Equal(20, svPoint.Volume);
    }

    [Fact]
    public void Convert_EncodesZeroBpmAndSvAsExtremeValues()
    {
        var qua = TestHelpers.CreateQua();
        qua.TimingPoints[0].Bpm = 0;
        qua.SliderVelocities[0].Multiplier = 0;

        var map = QuaConverter.Convert(qua, TestHelpers.CreateOptions());

        // The 0 BPM source point keeps its extreme beat length, then a
        // compensated timing change (1e-6 BPM) is emitted at the 0 SV,
        // which is clamped to the minimum 0.01x inherited multiplier.
        Assert.Equal(3, map.TimingPointsSection.TimingPoints.Count);
        Assert.Equal(10e10, map.TimingPointsSection.TimingPoints[0].BeatLength);
        Assert.Equal(6e10, map.TimingPointsSection.TimingPoints[1].BeatLength, 0);
        Assert.Equal(-10000, map.TimingPointsSection.TimingPoints[2].BeatLength, 0);
    }

    [Fact]
    public void Convert_CompensatesExtremeScrollVelocityAndShiftsSyntheticPoints()
    {
        var qua = TestHelpers.CreateQua();
        qua.SliderVelocities[0].Multiplier = 20;
        var options = TestHelpers.CreateOptions() with { Volume = 42 };

        var map = QuaConverter.Convert(qua, options);

        Assert.Equal(3, map.TimingPointsSection.TimingPoints.Count);

        var source = map.TimingPointsSection.TimingPoints[0];
        Assert.Equal(77, source.Time);
        Assert.Equal(500, source.BeatLength);
        Assert.Equal(1, source.Uninherited);

        var compensation = map.TimingPointsSection.TimingPoints[1];
        Assert.Equal(477, compensation.Time);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(1, compensation.Uninherited);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);

        var sv = map.TimingPointsSection.TimingPoints[2];
        Assert.Equal(477, sv.Time);
        Assert.Equal(-10, sv.BeatLength);
        Assert.Equal(0, sv.Uninherited);

        Assert.All(map.TimingPointsSection.TimingPoints, tp => Assert.Equal(42, tp.Volume));
    }

    [Theory]
    [InlineData(ScrollVelocityMode.NoScrollVelocity, 1)]
    [InlineData(ScrollVelocityMode.Clamped, 2)]
    [InlineData(ScrollVelocityMode.Compensated, 3)]
    public void Convert_ScrollVelocityModeControlsTimingPoints(ScrollVelocityMode mode, int expectedCount)
    {
        var qua = TestHelpers.CreateQua();
        qua.SliderVelocities[0].Multiplier = 20;
        var options = TestHelpers.CreateOptions() with { ScrollVelocity = mode };

        var map = QuaConverter.Convert(qua, options);

        Assert.Equal(expectedCount, map.TimingPointsSection.TimingPoints.Count);
    }

    [Fact]
    public void Convert_NegativeScrollVelocity_ExposesWarning()
    {
        var qua = TestHelpers.CreateQua();
        qua.SliderVelocities[0].Multiplier = -2;

        var map = QuaConverter.Convert(qua, TestHelpers.CreateOptions());

        Assert.Contains("Negative scroll velocity", Assert.Single(map.TimingPointsSection.Warnings));
    }

    [Theory]
    [InlineData("soft", "Soft")]
    [InlineData("normal", "Normal")]
    [InlineData("drum", "Drum")]
    public void Convert_MapsSampleSet(string input, string expected)
    {
        var options = TestHelpers.CreateOptions() with { SampleSet = input };

        var map = QuaConverter.Convert(TestHelpers.CreateQua(), options);

        Assert.Equal(expected, map.GeneralSection.SampleSet);
    }

    [Fact]
    public void Convert_PreservesOriginalCreatorWhenUnset()
    {
        var map = QuaConverter.Convert(TestHelpers.CreateQua(), TestHelpers.CreateOptions());

        Assert.Equal("Original Creator", map.MetadataSection.Creator);
    }

    [Fact]
    public void ToString_FormatsOsuSections()
    {
        var text = QuaConverter.Convert(TestHelpers.CreateQua(), TestHelpers.CreateOptions()).ToString();

        Assert.StartsWith("osu file format v14", text);
        Assert.Contains("[General]\nAudioFilename: song.ogg", text);
        Assert.Contains("[Difficulty]\nHPDrainRate:8\nCircleSize:4", text);
        Assert.Contains("[Metadata]\nTitle:Test Song", text);
        Assert.Contains("[HitObjects]\n64,192,77,1,0,0:0:0:0:", text);
    }
}
