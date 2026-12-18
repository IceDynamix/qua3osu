using qua3osu.Osu;
using qua3osu.Osu.BeatmapSections;
using Quaver.API.Enums;
using Quaver.API.Maps;
using Quaver.API.Maps.Structures;

namespace qua3osu.Tests;

public class TimingPointsSectionTests
{
    private static Qua CreateQua() => new()
    {
        Mode = GameMode.Keys4,
        Title = "Test Song",
        Artist = "Test Artist",
        Creator = "Original Creator",
        DifficultyName = "Hard",
        AudioFile = "song.ogg",
    };

    private static void AddTimingPoint(
        Qua qua, float time, float bpm, TimeSignature signature = TimeSignature.Quadruple) =>
        qua.TimingPoints.Add(new TimingPointInfo { StartTime = time, Bpm = bpm, Signature = signature });

    private static void AddScrollVelocity(Qua qua, float time, float multiplier) =>
        qua.SliderVelocities.Add(new SliderVelocityInfo { StartTime = time, Multiplier = multiplier });

    private static void AddHitObject(Qua qua, int startTime, int endTime) =>
        qua.HitObjects.Add(new HitObjectInfo
        {
            StartTime = startTime,
            EndTime = endTime,
            Lane = 1,
            Type = HitObjectType.Normal,
        });

    private static List<TimingPoint> Build(Qua qua, ScrollVelocityMode mode = ScrollVelocityMode.Compensated) =>
        BuildSection(qua, mode).TimingPoints;

    private static TimingPointsSection BuildSection(Qua qua, ScrollVelocityMode mode = ScrollVelocityMode.Compensated) =>
        new TimingPointsSection(qua, mode);

    private static List<TimingPoint> Uninherited(List<TimingPoint> points) =>
        points.Where(point => point.Uninherited == 1).ToList();

    private static TimingPoint PointAt(List<TimingPoint> points, float time, bool uninherited) =>
        Assert.Single(points, point => point.Time == time && (point.Uninherited == 1) == uninherited);

    // Effective scroll speed at a time, following osu!'s LegacyBeatmapDecoder:
    // every uninherited line also yields an effect point with speed 1x (so SV
    // resets at timing points), unless an inherited line at the same time
    // overrides it. Multiplier is proportional to BPM * SV.
    private static (double Bpm, double ScrollVelocity) EffectiveTiming(List<TimingPoint> points, float time)
    {
        var bpm = 0d;
        var scrollVelocity = 1d;
        foreach (var point in points.Where(p => p.Time <= time))
        {
            if (point.Uninherited == 1)
            {
                bpm = 60000 / point.BeatLength;
                scrollVelocity = 1;
            }
            else
            {
                scrollVelocity = -100 / point.BeatLength;
            }
        }

        return (bpm, scrollVelocity);
    }

    private static Qua CreateHighScrollVelocityQua()
    {
        // 120 BPM in 4/4: measures start at 1000, 3000, 5000, ...
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 20);
        AddHitObject(qua, 1000, 9000);
        return qua;
    }

    [Fact]
    public void InRangeScrollVelocity_ProducesNoCompensationPoint()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 2);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        Assert.Equal(2, points.Count);
        Assert.Equal(500, points[0].BeatLength);
        Assert.Equal(4, points[0].Meter);
        Assert.Equal(1, points[0].Uninherited);
        Assert.Equal(-50, points[1].BeatLength);
        Assert.Equal(0, points[1].Uninherited);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 2500);
        Assert.Equal(120, bpm);
        Assert.Equal(2, scrollVelocity);
    }

    [Fact]
    public void HighScrollVelocity_CompensatesBpmAndClampsInheritedMultiplier()
    {
        var points = Build(CreateHighScrollVelocityQua());

        // 20x is clamped to 10x, so the BPM doubles to keep BPM * SV unchanged.
        var compensation = PointAt(points, 2000, uninherited: true);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);

        var sv = PointAt(points, 2000, uninherited: false);
        Assert.Equal(-10, sv.BeatLength);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 2500);
        Assert.Equal(240, bpm);
        Assert.Equal(10, scrollVelocity);
        Assert.Equal(2400, bpm * scrollVelocity);
    }

    [Fact]
    public void HighScrollVelocity_RetainsBarlinesAtMeasureStarts()
    {
        var points = Build(CreateHighScrollVelocityQua());

        Assert.Equal(
            new float[] { 1000, 2000, 3000, 5000, 7000, 9000 },
            Uninherited(points).Select(point => point.Time).ToList());

        // The off-beat compensation point omits its barline, while each
        // resynchronized point on a measure start shows one.
        Assert.Equal(TimingPoint.OmitFirstBarline, PointAt(points, 2000, uninherited: true).BitFlag);
        Assert.All(
            Uninherited(points).Where(point => point.Time > 2000),
            point =>
            {
                Assert.Equal(250, point.BeatLength);
                Assert.Equal(1000, point.Meter);
                Assert.Equal(0, point.BitFlag);
            });
    }

    [Fact]
    public void LowScrollVelocity_CompensatesBpmDownwards()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 0.001f);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        // 0.001x is clamped to 0.01x, so the BPM drops to 12 to compensate.
        var compensation = PointAt(points, 2000, uninherited: true);
        Assert.Equal(5000, compensation.BeatLength, 0);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);

        Assert.Equal(-10000, PointAt(points, 2000, uninherited: false).BeatLength, 0);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 2500);
        Assert.Equal(12, bpm, 0);
        Assert.Equal(0.01, scrollVelocity, 2);
        Assert.Equal(0.12, bpm * scrollVelocity, 2);
    }

    [Theory]
    [InlineData(10f)]
    [InlineData(0.01f)]
    public void BoundarySliderVelocities_ProduceNoCompensationPoint(float multiplier)
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, multiplier);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        Assert.Equal(2, points.Count);
        Assert.Single(Uninherited(points));

        var (bpm, scrollVelocity) = EffectiveTiming(points, 2500);
        Assert.Equal(120, bpm);
        Assert.Equal(multiplier, scrollVelocity, 2);
    }

    [Fact]
    public void ReturnToInRange_RestoresBpmAndSourceMeterAtNextMeasure()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 20);
        AddScrollVelocity(qua, 4000, 2);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        var compensation = PointAt(points, 4000, uninherited: true);
        Assert.Equal(500, compensation.BeatLength);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);
        Assert.Equal(-50, PointAt(points, 4000, uninherited: false).BeatLength);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 4500);
        Assert.Equal(120, bpm);
        Assert.Equal(2, scrollVelocity);

        // The next measure start restores the source time signature and
        // is the last resynchronized point.
        var resync = PointAt(points, 5000, uninherited: true);
        Assert.Equal(500, resync.BeatLength);
        Assert.Equal(4, resync.Meter);
        Assert.Equal(0, resync.BitFlag);
        Assert.Equal(5000, Uninherited(points)[^1].Time);
    }

    [Fact]
    public void ExtremeScrollVelocityAtMeasureStart_DoesNotOmitFirstBarline()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 3000, 20);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        var compensation = PointAt(points, 3000, uninherited: true);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(0, compensation.BitFlag);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 3500);
        Assert.Equal(240, bpm);
        Assert.Equal(10, scrollVelocity);
    }

    [Fact]
    public void BpmChange_DenormalizedScrollVelocityResetsAtTimingPoint()
    {
        // In denormalized (BPM-affects-SV) maps, timing points reset the SV
        // multiplier; see Qua.NormalizeSVs in Quaver.API. The 20x SV from the
        // 120 BPM section therefore does not carry into the 60 BPM section.
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 20);
        AddTimingPoint(qua, 4000, 60);
        AddHitObject(qua, 1000, 12000);

        var points = Build(qua);

        Assert.Equal(new float[] { 1000, 2000, 3000, 4000 },
            Uninherited(points).Select(point => point.Time).ToList());

        var source = PointAt(points, 4000, uninherited: true);
        Assert.Equal(1000, source.BeatLength);
        Assert.Equal(4, source.Meter);

        var (bpmBefore, svBefore) = EffectiveTiming(points, 2500);
        Assert.Equal(240, bpmBefore);
        Assert.Equal(10, svBefore);

        var (bpmAfter, svAfter) = EffectiveTiming(points, 4500);
        Assert.Equal(60, bpmAfter);
        Assert.Equal(1, svAfter);
    }

    [Fact]
    public void NormalizedScrollVelocity_PersistsAcrossBpmChange()
    {
        // BPMDoesNotAffectScrollVelocity maps have absolute SVs: DenormalizeSVs
        // re-asserts the SV at the timing point (here as 4x under 60 BPM), so
        // the effective scroll speed is unchanged across the BPM change.
        var qua = CreateQua();
        qua.BPMDoesNotAffectScrollVelocity = true;
        qua.InitialScrollVelocity = 1;
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 2);
        AddTimingPoint(qua, 5000, 60);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        var source = PointAt(points, 5000, uninherited: true);
        Assert.Equal(1000, source.BeatLength);
        Assert.Equal(4, source.Meter);
        Assert.Equal(-25, PointAt(points, 5000, uninherited: false).BeatLength);

        var (bpmBefore, svBefore) = EffectiveTiming(points, 2500);
        Assert.Equal(120, bpmBefore);
        Assert.Equal(2, svBefore);

        var (bpmAfter, svAfter) = EffectiveTiming(points, 5500);
        Assert.Equal(60, bpmAfter);
        Assert.Equal(4, svAfter);
        Assert.Equal(bpmBefore * svBefore, bpmAfter * svAfter);
    }

    [Fact]
    public void NormalizedExtremeScrollVelocity_CompensationReappliedAtBpmChange()
    {
        // The normalized 20x SV is re-asserted at the 60 BPM timing point as
        // 40x, so compensation is re-applied against the new BPM.
        var qua = CreateQua();
        qua.BPMDoesNotAffectScrollVelocity = true;
        qua.InitialScrollVelocity = 1;
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 20);
        AddTimingPoint(qua, 5000, 60);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        Assert.Equal(new float[] { 1000, 2000, 3000, 5000, 9000 },
            Uninherited(points).Select(point => point.Time).ToList());

        // The compensation point replaces the source timing point at 5000:
        // osu! keeps only the first timing point at a timestamp.
        var compensation = PointAt(points, 5000, uninherited: true);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(0, compensation.BitFlag);

        var (bpmBefore, svBefore) = EffectiveTiming(points, 2500);
        Assert.Equal(240, bpmBefore);
        Assert.Equal(10, svBefore);

        var (bpmAfter, svAfter) = EffectiveTiming(points, 5500);
        Assert.Equal(240, bpmAfter);
        Assert.Equal(10, svAfter);
    }

    // Quaver supports zero (freeze) and negative (reverse) SV, but osu!
    // cannot represent either: its scroll speed is clamped to positive
    // 0.01-10x. Non-positive SVs are mapped to a near-zero BPM freeze.
    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    public void NonPositiveScrollVelocity_UsesNearZeroBpmAndMinimumMultiplier(float multiplier)
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, multiplier);
        AddHitObject(qua, 1000, 2500);

        var points = Build(qua);

        Assert.Equal(3, points.Count);
        var compensation = PointAt(points, 2000, uninherited: true);
        Assert.Equal(6e10, compensation.BeatLength, 0);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);
        Assert.Equal(-10000, PointAt(points, 2000, uninherited: false).BeatLength, 0);
    }

    [Fact]
    public void FractionalTimes_ArePreserved()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 100.5f, 120);
        AddScrollVelocity(qua, 500.25f, 20);
        AddHitObject(qua, 100, 500);

        var points = Build(qua);

        Assert.Equal(3, points.Count);
        Assert.Equal(100.5f, points[0].Time);
        Assert.Equal(500.25f, points[1].Time);
        Assert.Equal(250, points[1].BeatLength);
        Assert.Equal(500.25f, points[2].Time);
        Assert.StartsWith("500.25,250,1000,", points[1].ToString());
    }

    [Fact]
    public void TimeSignature_PropagatesAndDrivesBarlineResyncSpacing()
    {
        // 120 BPM in 3/4: measures are 1500ms, starting at 1000.
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120, TimeSignature.Triple);
        AddScrollVelocity(qua, 2000, 20);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        Assert.Equal(3, points[0].Meter);
        Assert.Equal(
            new float[] { 1000, 2000, 2500, 4000, 5500, 7000, 8500 },
            Uninherited(points).Select(point => point.Time).ToList());
    }

    [Fact]
    public void FractionalBpm_BarlineResyncTimesAreRoundedMeasureStarts()
    {
        // 127 BPM in 4/4: measures are ~1889.76ms, starting at 1000.
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 127);
        AddScrollVelocity(qua, 2000, 20);
        AddHitObject(qua, 1000, 10000);

        var points = Build(qua);

        Assert.Equal(
            new float[] { 1000, 2000, 2890, 4780, 6669, 8559 },
            Uninherited(points).Select(point => point.Time).ToList());
        Assert.Equal(236.22, PointAt(points, 2000, uninherited: true).BeatLength, 1);
    }

    [Fact]
    public void NoSliderVelocities_TimingPointsPassThroughUnchanged()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddTimingPoint(qua, 3000, 60);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        Assert.Equal(2, points.Count);
        Assert.Equal(500, points[0].BeatLength);
        Assert.Equal(1000, points[1].BeatLength);
        Assert.All(points, point => Assert.Equal(1, point.Uninherited));
    }

    [Fact]
    public void ScrollVelocityBeforeFirstTimingPoint_CompensatedUsingFirstBpm()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 500, 20);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        var compensation = PointAt(points, 500, uninherited: true);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(TimingPoint.OmitFirstBarline, compensation.BitFlag);
        Assert.Equal(-10, PointAt(points, 500, uninherited: false).BeatLength);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 750);
        Assert.Equal(240, bpm);
        Assert.Equal(10, scrollVelocity);

        // The SV started before the timing point, so it resets there.
        var (bpmAfter, svAfter) = EffectiveTiming(points, 1500);
        Assert.Equal(120, bpmAfter);
        Assert.Equal(1, svAfter);
    }

    [Fact]
    public void TimingPointAndScrollVelocityAtSameTime_CompensationReplacesSourceTimingPoint()
    {
        // An SV exactly on a timing point applies under the new BPM. Its
        // compensation point replaces the source timing point, because
        // osu! keeps only the first timing point at a timestamp.
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 1000, 20);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        var compensation = PointAt(points, 1000, uninherited: true);
        Assert.Equal(250, compensation.BeatLength);
        Assert.Equal(1000, compensation.Meter);
        Assert.Equal(0, compensation.BitFlag);

        var (bpm, scrollVelocity) = EffectiveTiming(points, 1000);
        Assert.Equal(240, bpm);
        Assert.Equal(10, scrollVelocity);
    }

    [Fact]
    public void ExtremeScrollVelocityWithoutHitObjects_EmitsNoBarlineResync()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 20);

        var points = Build(qua);

        Assert.Equal(3, points.Count);
        Assert.Equal(new float[] { 1000, 2000 }, Uninherited(points).Select(point => point.Time).ToList());
    }

    [Fact]
    public void NoTimingPoints_SliderVelocitiesPassThrough()
    {
        var qua = CreateQua();
        AddScrollVelocity(qua, 1000, 20);
        AddScrollVelocity(qua, 2000, 0);
        AddScrollVelocity(qua, 3000, 2);

        var points = Build(qua);

        Assert.Equal(3, points.Count);
        Assert.All(points, point => Assert.Equal(0, point.Uninherited));
        Assert.Equal(-5, points[0].BeatLength);
        Assert.Equal(-10000, points[1].BeatLength, 0);
        Assert.Equal(-50, points[2].BeatLength);
    }

    [Fact]
    public void EmptyQua_ProducesNoTimingPoints()
    {
        var points = Build(CreateQua());

        Assert.Empty(points);
    }

    [Fact]
    public void UnsortedInput_OutputIsChronological()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 3000, 60);
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 4000, 4);
        AddScrollVelocity(qua, 2000, 2);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua);

        for (var i = 1; i < points.Count; i++)
            Assert.True(points[i].Time >= points[i - 1].Time);
        Assert.Equal(new double[] { 500, 1000 }, Uninherited(points).Select(point => point.BeatLength).ToList());
    }

    [Fact]
    public void ClampedHighScrollVelocity_PassesThroughWithoutCompensation()
    {
        var points = Build(CreateHighScrollVelocityQua(), ScrollVelocityMode.Clamped);

        Assert.Equal(2, points.Count);
        Assert.Equal(new float[] { 1000 }, Uninherited(points).Select(point => point.Time).ToList());
        Assert.Equal(-5, points[1].BeatLength);

        // The written 20x is left for osu! to clamp to 10x.
        var (bpm, scrollVelocity) = EffectiveTiming(points, 2500);
        Assert.Equal(120, bpm);
        Assert.Equal(20, scrollVelocity);
    }

    [Fact]
    public void ClampedLowScrollVelocity_PassesThroughWithoutCompensation()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 0.001f);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua, ScrollVelocityMode.Clamped);

        Assert.Equal(2, points.Count);
        Assert.Equal(-100000, points[1].BeatLength, 0);
    }

    [Fact]
    public void ClampedZeroScrollVelocity_UsesMinimumBeatLength()
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 0);
        AddHitObject(qua, 1000, 2500);

        var points = Build(qua, ScrollVelocityMode.Clamped);

        Assert.Equal(2, points.Count);
        Assert.Equal(-10000, points[1].BeatLength, 0);
    }

    [Fact]
    public void NoScrollVelocity_StripsAllSliderVelocities()
    {
        var points = Build(CreateHighScrollVelocityQua(), ScrollVelocityMode.NoScrollVelocity);

        var point = Assert.Single(points);
        Assert.Equal(500, point.BeatLength);
        Assert.Equal(1, point.Uninherited);
    }

    [Fact]
    public void NoScrollVelocity_WithoutTimingPoints_ProducesNoPoints()
    {
        var qua = CreateQua();
        AddScrollVelocity(qua, 1000, 20);
        AddScrollVelocity(qua, 2000, 2);

        var points = Build(qua, ScrollVelocityMode.NoScrollVelocity);

        Assert.Empty(points);
    }

    [Fact]
    public void ClampedNormalizedScrollVelocity_DenormalizesAndPersistsAcrossBpmChange()
    {
        var qua = CreateQua();
        qua.BPMDoesNotAffectScrollVelocity = true;
        qua.InitialScrollVelocity = 1;
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 2);
        AddTimingPoint(qua, 5000, 60);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua, ScrollVelocityMode.Clamped);

        Assert.Equal(new double[] { 500, -50, 1000, -25 }, points.Select(point => point.BeatLength).ToList());

        var (bpmBefore, svBefore) = EffectiveTiming(points, 2500);
        Assert.Equal(120, bpmBefore);
        Assert.Equal(2, svBefore);

        var (bpmAfter, svAfter) = EffectiveTiming(points, 5500);
        Assert.Equal(60, bpmAfter);
        Assert.Equal(4, svAfter);
    }

    [Fact]
    public void NoScrollVelocity_NormalizedMap_EmitsOnlySourceTimingPoints()
    {
        var qua = CreateQua();
        qua.BPMDoesNotAffectScrollVelocity = true;
        qua.InitialScrollVelocity = 1;
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 2);
        AddTimingPoint(qua, 5000, 60);
        AddHitObject(qua, 1000, 9000);

        var points = Build(qua, ScrollVelocityMode.NoScrollVelocity);

        Assert.Equal(new double[] { 500, 1000 }, points.Select(point => point.BeatLength).ToList());
        Assert.All(points, point => Assert.Equal(1, point.Uninherited));
    }

    [Theory]
    [InlineData(ScrollVelocityMode.NoScrollVelocity, 0)]
    [InlineData(ScrollVelocityMode.Clamped, 1)]
    [InlineData(ScrollVelocityMode.Compensated, 1)]
    public void NegativeScrollVelocity_WarnsOnceExceptInNsvMode(ScrollVelocityMode mode, int expectedCount)
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, -5);
        AddScrollVelocity(qua, 3000, -2);
        AddHitObject(qua, 1000, 9000);

        var section = BuildSection(qua, mode);

        Assert.Equal(expectedCount, section.Warnings.Count);
        if (expectedCount == 1)
            Assert.Contains("Negative scroll velocity", Assert.Single(section.Warnings));
    }

    [Theory]
    [InlineData(ScrollVelocityMode.NoScrollVelocity, 0)]
    [InlineData(ScrollVelocityMode.Clamped, 1)]
    [InlineData(ScrollVelocityMode.Compensated, 0)]
    public void ZeroScrollVelocity_WarnsOnlyInSvMode(ScrollVelocityMode mode, int expectedCount)
    {
        var qua = CreateQua();
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, 0);
        AddHitObject(qua, 1000, 9000);

        var section = BuildSection(qua, mode);

        Assert.Equal(expectedCount, section.Warnings.Count);
        if (expectedCount == 1)
            Assert.Contains("Zero scroll velocity", Assert.Single(section.Warnings));
    }

    [Fact]
    public void NormalizedNegativeScrollVelocity_WarnsAfterDenormalization()
    {
        var qua = CreateQua();
        qua.BPMDoesNotAffectScrollVelocity = true;
        qua.InitialScrollVelocity = 1;
        AddTimingPoint(qua, 1000, 120);
        AddScrollVelocity(qua, 2000, -5);
        AddHitObject(qua, 1000, 9000);

        var section = BuildSection(qua, ScrollVelocityMode.Compensated);

        Assert.Contains("Negative scroll velocity", Assert.Single(section.Warnings));
    }
}
