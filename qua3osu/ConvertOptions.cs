namespace qua3osu;

public enum ScrollVelocityMode
{
    NoScrollVelocity,
    Clamped,
    Compensated,
}

public sealed record ConvertOptions(
    double OverallDifficulty,
    double HpDrainRate,
    int Volume,
    string? Creator,
    string SampleSet,
    int AudioOffset,
    ScrollVelocityMode ScrollVelocity);
