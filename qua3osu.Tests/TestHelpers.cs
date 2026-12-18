using Quaver.API.Enums;
using Quaver.API.Maps;
using Quaver.API.Maps.Structures;

namespace qua3osu.Tests;

internal static class TestHelpers
{
    public static Qua CreateQua()
    {
        var qua = new Qua
        {
            Mode = GameMode.Keys4,
            Title = "Test Song",
            Artist = "Test Artist",
            Creator = "Original Creator",
            DifficultyName = "Hard",
            AudioFile = "song.ogg",
            BackgroundFile = "background.png",
            SongPreviewTime = 1000,
        };

        qua.TimingPoints.Add(new TimingPointInfo
        {
            StartTime = 100,
            Bpm = 120,
            Signature = TimeSignature.Quadruple,
        });
        qua.SliderVelocities.Add(new SliderVelocityInfo
        {
            StartTime = 500,
            Multiplier = 2,
        });
        qua.HitObjects.Add(new HitObjectInfo
        {
            StartTime = 100,
            Lane = 1,
            Type = HitObjectType.Normal,
        });
        qua.HitObjects.Add(new HitObjectInfo
        {
            StartTime = 200,
            EndTime = 500,
            Lane = 4,
            Type = HitObjectType.Normal,
        });
        qua.Bookmarks.Add(new BookmarkInfo { StartTime = 300 });

        return qua;
    }

    public static ConvertOptions CreateOptions() => new(
        OverallDifficulty: 8,
        HpDrainRate: 8,
        Volume: 20,
        Creator: null,
        SampleSet: "soft",
        AudioOffset: -23,
        ScrollVelocity: ScrollVelocityMode.Compensated);

    public static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "qua3osu-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
