namespace qua3osu;

public sealed record ConvertOptions(
    double OverallDifficulty,
    double HpDrainRate,
    int Volume,
    string? Creator,
    string SampleSet,
    int AudioOffset);
