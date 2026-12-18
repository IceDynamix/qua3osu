using System.CommandLine;
using System.IO.Compression;
using qua3osu.Osu;
using Quaver.API.Maps;

namespace qua3osu;

public class ConvertAction
{
    private static readonly HashSet<string> KeptAssetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".mp3",
        ".ogg",
        ".wav",
    };

    private readonly ConvertCommand _command;
    private int _verbosity = 1;

    public ConvertAction(ConvertCommand command)
    {
        _command = command;
    }

    public int Convert(ParseResult result)
    {
        _verbosity = result.GetValue(_command.Verbosity);

        var options = new ConvertOptions(
            result.GetValue(_command.Od),
            result.GetValue(_command.Hp),
            result.GetValue(_command.Volume),
            result.GetValue(_command.Creator),
            result.GetValue(_command.SampleSet) ?? "soft",
            result.GetValue(_command.Offset),
            (result.GetValue(_command.ScrollVelocity) ?? "bpm") switch
            {
                "nsv" => ScrollVelocityMode.NoScrollVelocity,
                "sv" => ScrollVelocityMode.Clamped,
                _ => ScrollVelocityMode.Compensated,
            });
        var output = result.GetValue(_command.Output);

        var listOfFiles = new List<string>();
        foreach (var inputPath in result.GetValue(_command.Input) ?? [])
        {
            if (Directory.Exists(inputPath))
            {
                listOfFiles.AddRange(Directory.GetFiles(inputPath).Where(CanConvertPath));
            }
            else if (File.Exists(inputPath) && CanConvertPath(inputPath))
            {
                listOfFiles.Add(inputPath);
            }
        }

        listOfFiles = listOfFiles
            .Distinct(StringComparer.Ordinal)
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        if (listOfFiles.Count == 0)
        {
            Console.Error.WriteLine("No files found");
            return 1;
        }

        Print($"Found {listOfFiles.Count} maps or mapsets to convert", 2);

        var failed = false;
        foreach (var path in listOfFiles)
        {
            Print($"Converting {path}", 2);
            try
            {
                if (Path.GetExtension(path).Equals(".qp", StringComparison.OrdinalIgnoreCase))
                {
                    ConvertMapset(path, output, options);
                    Print($"Finished converting mapset {path}", 2);
                }
                else
                {
                    ConvertMapFile(path, output, options);
                    Print($"Finished converting map {path}", 2);
                }
            }
            catch (Exception e)
            {
                failed = true;
                Console.Error.WriteLine($"Could not convert map or mapset {path}: {e.Message}");
            }
        }

        return failed ? 1 : 0;
    }

    private void ConvertMapset(string mapsetPath, string? outputDirectory, ConvertOptions options)
    {
        var outputDir = GetOutputDirectory(mapsetPath, outputDirectory);
        Directory.CreateDirectory(outputDir);

        var folderName = Path.GetFileNameWithoutExtension(mapsetPath);
        var oszPath = Path.Combine(outputDir, folderName + ".osz");
        var extractDir = Directory.CreateTempSubdirectory("qua3osu-").FullName;
        var tempOszPath = Path.Combine(outputDir, $".{folderName}-{Guid.NewGuid():N}.osz");

        try
        {
            ZipFile.ExtractToDirectory(mapsetPath, extractDir, overwriteFiles: true);

            foreach (var file in Directory.GetFiles(extractDir))
            {
                var extension = Path.GetExtension(file);
                switch (extension.ToLowerInvariant())
                {
                    case ".qua":
                        var osuPath = Path.ChangeExtension(file, ".osu");

                        var qua = Qua.Parse(file);
                        Print("Parsed qua", 3);

                        var map = QuaConverter.Convert(qua, options);
                        PrintWarnings(map, mapsetPath);
                        Print("Converted qua to osu! map object", 3);

                        File.WriteAllText(osuPath, map.ToString());
                        Print($"Written to osuPath {osuPath}", 3);
                        File.Delete(file);
                        break;
                    default:
                        if (KeptAssetExtensions.Contains(extension))
                        {
                            Print($"Kept file {file} in directory", 3);
                        }
                        else
                        {
                            Print($"Removed file {file}", 3);
                            File.Delete(file);
                        }

                        break;
                }
            }

            ZipFile.CreateFromDirectory(extractDir, tempOszPath);
            File.Move(tempOszPath, oszPath, overwrite: true);
            Print("Created new .osz", 3);
        }
        finally
        {
            if (File.Exists(tempOszPath))
                File.Delete(tempOszPath);
            if (Directory.Exists(extractDir))
                Directory.Delete(extractDir, recursive: true);
        }
    }

    private void ConvertMapFile(string filePath, string? outputDirectory, ConvertOptions options)
    {
        var outputDir = GetOutputDirectory(filePath, outputDirectory);
        Directory.CreateDirectory(outputDir);

        var osuPath = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(filePath) + ".osu");

        var qua = Qua.Parse(filePath);
        Print("Parsed qua", 3);

        var map = QuaConverter.Convert(qua, options);
        PrintWarnings(map, filePath);
        Print("Converted qua to osu! map object", 3);

        File.WriteAllText(osuPath, map.ToString());
        Print($"Written to path {osuPath}", 3);
    }

    private static string GetOutputDirectory(string inputPath, string? explicitOutput)
    {
        if (!string.IsNullOrWhiteSpace(explicitOutput))
            return Path.GetFullPath(explicitOutput);

        return Path.GetDirectoryName(Path.GetFullPath(inputPath)) ?? Directory.GetCurrentDirectory();
    }

    private static bool CanConvertPath(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".qp", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".qua", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrintWarnings(OsuBeatmap map, string path)
    {
        foreach (var warning in map.TimingPointsSection.Warnings)
            Console.Error.WriteLine($"Warning in {path}: {warning}");
    }

    private void Print(string message, int minVerbosity = 1)
    {
        if (_verbosity >= minVerbosity)
            Console.WriteLine(message);
    }
}
