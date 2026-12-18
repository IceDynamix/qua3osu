using System.Text;
using Quaver.API.Maps;

namespace qua3osu.Osu.BeatmapSections
{
    public class TimingPointsSection : BeatmapSection
    {
        private const float MinOsuScrollVelocity = 0.01f;
        private const float MaxOsuScrollVelocity = 10f;
        private const double FloatTolerance = 0.000001;

        public List<TimingPoint> TimingPoints;
        public readonly List<string> Warnings = new();

        public TimingPointsSection(Qua qua, ScrollVelocityMode scrollVelocityMode = ScrollVelocityMode.Compensated)
        {
            if (scrollVelocityMode == ScrollVelocityMode.NoScrollVelocity)
            {
                TimingPoints = qua.TimingPoints
                    .OrderBy(timingPoint => timingPoint.StartTime)
                    .Select(timingPoint => new TimingPoint(timingPoint))
                    .ToList();
                return;
            }

            if (qua.BPMDoesNotAffectScrollVelocity)
            {
                qua.SortTimingPoints();
                qua.SortSliderVelocities();
                qua.DenormalizeSVs();
            }

            AddScrollVelocityWarnings(qua, scrollVelocityMode);

            TimingPoints = scrollVelocityMode == ScrollVelocityMode.Clamped
                ? BuildClampedTimingPoints(qua)
                : BuildTimingPoints(qua);
        }

        // Runs after denormalization, so normalized maps are checked in denormalized form.
        // One warning per kind per map, reporting the earliest occurrence.
        private void AddScrollVelocityWarnings(Qua qua, ScrollVelocityMode scrollVelocityMode)
        {
            var scrollVelocities = qua.SliderVelocities.OrderBy(sv => sv.StartTime).ToList();

            var negative = scrollVelocities.FirstOrDefault(sv => sv.Multiplier < 0);
            if (negative != null)
            {
                var consequence = scrollVelocityMode == ScrollVelocityMode.Clamped
                    ? "clamped to the minimum scroll velocity"
                    : "converted to a near-frozen scroll velocity";
                Warnings.Add(
                    $"Negative scroll velocity ({negative.Multiplier}x at {negative.StartTime}ms) " +
                    $"cannot be represented in osu!; it will be {consequence}");
            }

            // In bpm mode a 0x scroll velocity is compensated into a near-frozen scroll correctly.
            if (scrollVelocityMode == ScrollVelocityMode.Clamped)
            {
                var zero = scrollVelocities.FirstOrDefault(sv => sv.Multiplier == 0);
                if (zero != null)
                {
                    Warnings.Add(
                        $"Zero scroll velocity at {zero.StartTime}ms cannot be represented in osu!; " +
                        "it will be clamped to the minimum scroll velocity");
                }
            }
        }

        protected override string SectionTitle => "TimingPoints";

        public override string ToString()
        {
            var lines = new StringBuilder();
            lines.AppendLine(FormatTitle());
            TimingPoints.ForEach(tp => lines.AppendLine(tp.ToString()));
            return lines.ToString();
        }

        // Pass scroll velocities through unchanged; osu! clamps the inherited multiplier to 0.01-10x.
        private static List<TimingPoint> BuildClampedTimingPoints(Qua qua) =>
            qua.TimingPoints
                .Select(timingPoint => new TimingPoint(timingPoint))
                .Concat(qua.SliderVelocities.Select(sv => new TimingPoint(sv)))
                .OrderBy(point => point.Time)
                .ToList();

        private static List<TimingPoint> BuildTimingPoints(Qua qua)
        {
            const int largeMeter = 1000;
            var timingPoints = qua.TimingPoints.OrderBy(x => x.StartTime).ToList();
            var scrollVelocities = qua.SliderVelocities.OrderBy(x => x.StartTime).ToList();

            if (timingPoints.Count == 0)
                return scrollVelocities.Select(sv => new TimingPoint(sv)).ToList();

            var barlineResyncEndTime = qua.HitObjects.Count > 0
                ? qua.HitObjects.Max(x => Math.Max(x.StartTime, x.EndTime))
                : timingPoints.Max(x => x.StartTime);

            var output = new List<TimingPoint>();
            var timingPointIndex = 0;
            var scrollVelocityIndex = 0;

            // Track the source map state separately from the BPM currently written to osu!.
            var currentBpm = timingPoints[0].Bpm;
            var currentOutputBpm = (double) currentBpm;
            var currentTimingPointStart = timingPoints[0].StartTime;
            var currentMeter = (int) timingPoints[0].Signature;
            var currentScrollVelocity = 1f;
            var hasScrollVelocity = false;
            var hasOutputTimingPoint = false;
            double? nextBarlineResyncTime = null;

            // Merge BPM, SV, and synthetic barline resync changes into one chronological event stream.
            while (timingPointIndex < timingPoints.Count ||
                   scrollVelocityIndex < scrollVelocities.Count ||
                   nextBarlineResyncTime != null)
            {
                var nextTimingPointTime = timingPointIndex < timingPoints.Count
                    ? timingPoints[timingPointIndex].StartTime
                    : double.PositiveInfinity;
                var nextScrollVelocityTime = scrollVelocityIndex < scrollVelocities.Count
                    ? scrollVelocities[scrollVelocityIndex].StartTime
                    : double.PositiveInfinity;
                var nextResyncTime = nextBarlineResyncTime ?? double.PositiveInfinity;
                var time = Math.Min(Math.Min(nextTimingPointTime, nextScrollVelocityTime), nextResyncTime);
                var sourceTimingPointChanged = false;
                var barlineResyncDue = nextBarlineResyncTime != null &&
                                       NearlyEqual(time, nextBarlineResyncTime.Value);

                while (timingPointIndex < timingPoints.Count && timingPoints[timingPointIndex].StartTime == time)
                {
                    var timingPoint = timingPoints[timingPointIndex++];
                    currentBpm = timingPoint.Bpm;
                    currentOutputBpm = currentBpm;
                    currentTimingPointStart = timingPoint.StartTime;
                    currentMeter = (int) timingPoint.Signature;
                    output.Add(new TimingPoint(timingPoint));
                    hasOutputTimingPoint = true;
                    sourceTimingPointChanged = true;
                }

                // A source timing point already restores the correct barline phase.
                if (sourceTimingPointChanged)
                    nextBarlineResyncTime = null;

                var scrollVelocityChanged = false;
                while (scrollVelocityIndex < scrollVelocities.Count && scrollVelocities[scrollVelocityIndex].StartTime == time)
                {
                    var scrollVelocity = scrollVelocities[scrollVelocityIndex++];
                    currentScrollVelocity = scrollVelocity.Multiplier;
                    hasScrollVelocity = true;
                    scrollVelocityChanged = true;
                }

                // quaver renders objects using a denormalized version, so it follows
                // osu behavior where a regular red line resets the sv back to 1.0x
                // (unnormalized) unless there's an sv on the same timestamp (which
                // denormalization adds automatically)
                if (sourceTimingPointChanged && !scrollVelocityChanged)
                {
                    hasScrollVelocity = false;
                    currentScrollVelocity = 1f;
                }

                if (!hasScrollVelocity)
                    continue;

                // Keep BPM * SV unchanged while constraining osu!'s inherited multiplier.
                var (targetBpm, targetScrollVelocity) = GetOutputTiming(currentBpm, currentScrollVelocity);

                if (!hasOutputTimingPoint || !NearlyEqual(currentOutputBpm, targetBpm))
                {
                    var isMeasureStart = IsMeasureStart(time, currentTimingPointStart, currentBpm, currentMeter);
                    var requiresBpmCompensation = !NearlyEqual(targetBpm, currentBpm);
                    var meter = isMeasureStart && !requiresBpmCompensation
                        ? currentMeter
                        : largeMeter;

                    // osu! keeps only the first timing point at a timestamp, so a compensation
                    // point must replace any source timing point just emitted at this time
                    output.RemoveAll(point => point.Time == (float) time && point.Uninherited == 1);

                    // Suppress shifted barlines; a point on a measure start still displays its first barline.
                    output.Add(TimingPoint.TimingChange((float) time, targetBpm, meter, !isMeasureStart));
                    currentOutputBpm = targetBpm;
                    hasOutputTimingPoint = true;

                    if (!isMeasureStart || requiresBpmCompensation)
                    {
                        nextBarlineResyncTime = GetNextMeasureStart(
                            time, currentTimingPointStart, currentBpm, currentMeter, barlineResyncEndTime);
                    }
                    else if (barlineResyncDue)
                    {
                        // This aligned timing change also fulfils the pending resync.
                        nextBarlineResyncTime = null;
                    }
                }

                if (barlineResyncDue && nextBarlineResyncTime != null &&
                    NearlyEqual(time, nextBarlineResyncTime.Value))
                {
                    var requiresBpmCompensation = !NearlyEqual(currentOutputBpm, currentBpm);
                    var meter = requiresBpmCompensation ? largeMeter : currentMeter;

                    // Keep emitting only source-aligned barlines while the compensated BPM remains active.
                    output.Add(TimingPoint.TimingChange((float) time, currentOutputBpm, meter, false));
                    nextBarlineResyncTime = requiresBpmCompensation
                        ? GetNextMeasureStart(
                            time, currentTimingPointStart, currentBpm, currentMeter, barlineResyncEndTime)
                        : null;
                }

                output.Add(TimingPoint.ScrollVelocity((float)time, targetScrollVelocity));
            }

            return output;
        }

        private static (double Bpm, double ScrollVelocity) GetOutputTiming(float bpm, float scrollVelocity)
        {
            if (bpm <= 0 || scrollVelocity <= 0)
                return (1e-6, MinOsuScrollVelocity);

            // Compensate for clamping by moving the remaining scale into the BPM.
            if (scrollVelocity < MinOsuScrollVelocity)
                return (bpm * scrollVelocity / MinOsuScrollVelocity, MinOsuScrollVelocity);

            if (scrollVelocity > MaxOsuScrollVelocity)
                return (bpm * scrollVelocity / MaxOsuScrollVelocity, MaxOsuScrollVelocity);

            return (bpm, scrollVelocity);
        }

        private static bool IsMeasureStart(double time, double timingPointStart, double bpm, int meter)
        {
            if (bpm <= 0 || meter <= 0)
                return false;

            var measureLength = 60000 / bpm * meter;
            var measuresFromStart = (time - timingPointStart) / measureLength;
            return NearlyEqual(measuresFromStart, Math.Round(measuresFromStart));
        }

        private static double? GetNextMeasureStart(
            double time, double timingPointStart, double bpm, int meter, double endTime)
        {
            if (bpm <= 0 || meter <= 0)
                return null;

            var measureLength = 60000 / bpm * meter;
            var measuresFromStart = (time - timingPointStart) / measureLength;
            var nextMeasureIndex = Math.Floor(measuresFromStart) + 1;

            while (true)
            {
                var nextMeasureStart = timingPointStart + nextMeasureIndex * measureLength;
                if (nextMeasureStart > endTime)
                    return null;

                var roundedMeasureStart = Math.Round(nextMeasureStart);
                if (roundedMeasureStart > time)
                    return roundedMeasureStart;

                nextMeasureIndex++;
            }
        }

        private static bool NearlyEqual(double x, double y) => Math.Abs(x - y) < FloatTolerance;
    }
}
