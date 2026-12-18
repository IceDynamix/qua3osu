using qua3osu.Osu;
using Quaver.API.Maps;

namespace qua3osu;

public static class QuaConverter
{
    public static OsuBeatmap Convert(Qua qua, ConvertOptions options)
    {
        var map = new OsuBeatmap(qua, options.ScrollVelocity)
        {
            GeneralSection =
            {
                SampleSet = options.SampleSet switch
                {
                    "normal" => "Normal",
                    "drum" => "Drum",
                    _ => "Soft"
                }
            },
            DifficultySection =
            {
                OverallDifficulty = options.OverallDifficulty,
                HpDrainRate = options.HpDrainRate
            },
        };
        map.MetadataSection.Creator = options.Creator ?? map.MetadataSection.Creator;

        var offset = options.AudioOffset;
        map.GeneralSection.PreviewTime += offset;
        map.EditorSection.Bookmarks = map.EditorSection.Bookmarks.Select(t => t + offset).ToList();
        map.HitObjectsSection.HitObjects.ForEach(h =>
        {
            h.Time += offset;
            if (h.IsLongNote)
                h.EndTime += offset;
        });
        map.TimingPointsSection.TimingPoints.ForEach(tp =>
        {
            tp.Time += offset;
            tp.Volume = options.Volume;
        });

        return map;
    }
}
