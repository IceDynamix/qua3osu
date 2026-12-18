using System.IO.Compression;
using qua3osu.Tests;
using Quaver.API.Maps;

namespace qua3osu.Tests;

public class ConvertActionTests
{
    private static int Run(params string[] args)
    {
        var command = new ConvertCommand();
        var action = new ConvertAction(command);
        command.SetAction(action.Convert);
        return command.Parse(args).Invoke();
    }

    [Fact]
    public void ConvertsDirectQuaFileToOsu()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var quaPath = Path.Combine(directory, "map.qua");
            TestHelpers.CreateQua().Save(quaPath);

            var exitCode = Run(quaPath, "-v", "0");

            Assert.Equal(0, exitCode);
            var osuPath = Path.Combine(directory, "map.osu");
            Assert.True(File.Exists(osuPath));
            var osu = File.ReadAllText(osuPath);
            Assert.Contains("Title:Test Song", osu);
            Assert.Contains("CircleSize:4", osu);
            Assert.Contains("64,192,77,1,0,0:0:0:0:", osu);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void CreatesMissingOutputDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var quaPath = Path.Combine(directory, "map.qua");
            TestHelpers.CreateQua().Save(quaPath);
            var outputDirectory = Path.Combine(directory, "nested", "output");

            var exitCode = Run(quaPath, "--output", outputDirectory, "-v", "0");

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(Path.Combine(outputDirectory, "map.osu")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertsMapsetAndPreservesSupportedAssets()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var mapsetSource = Path.Combine(directory, "source");
            Directory.CreateDirectory(mapsetSource);
            TestHelpers.CreateQua().Save(Path.Combine(mapsetSource, "map.qua"));
            File.WriteAllText(Path.Combine(mapsetSource, "song.ogg"), "audio");
            File.WriteAllText(Path.Combine(mapsetSource, "background.PNG"), "image");
            File.WriteAllText(Path.Combine(mapsetSource, "notes.txt"), "remove me");

            var qpPath = Path.Combine(directory, "mapset.qp");
            ZipFile.CreateFromDirectory(mapsetSource, qpPath);

            var exitCode = Run(qpPath, "-v", "0");

            Assert.Equal(0, exitCode);
            var oszPath = Path.Combine(directory, "mapset.osz");
            Assert.True(File.Exists(oszPath));

            using var archive = ZipFile.OpenRead(oszPath);
            var entries = archive.Entries.Select(entry => entry.FullName).OrderBy(name => name).ToList();
            Assert.Equal(["background.PNG", "map.osu", "song.ogg"], entries);

            using var mapEntry = archive.GetEntry("map.osu")!.Open();
            using var reader = new StreamReader(mapEntry);
            var osu = reader.ReadToEnd();
            Assert.Contains("AudioFilename: song.ogg", osu);
            Assert.Contains("64,192,77,1,0,0:0:0:0:", osu);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertMapsetDoesNotDeleteExistingOutputDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var mapsetSource = Path.Combine(directory, "source");
            Directory.CreateDirectory(mapsetSource);
            TestHelpers.CreateQua().Save(Path.Combine(mapsetSource, "map.qua"));
            var qpPath = Path.Combine(directory, "mapset.qp");
            ZipFile.CreateFromDirectory(mapsetSource, qpPath);

            var existingDirectory = Path.Combine(directory, "mapset");
            Directory.CreateDirectory(existingDirectory);
            var existingFile = Path.Combine(existingDirectory, "keep.txt");
            File.WriteAllText(existingFile, "do not delete");

            var exitCode = Run(qpPath, "-v", "0");

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(existingFile));
            Assert.Equal("do not delete", File.ReadAllText(existingFile));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertMapsetKeepsExistingOszWhenConversionFails()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var mapsetSource = Path.Combine(directory, "source");
            Directory.CreateDirectory(mapsetSource);
            File.WriteAllText(Path.Combine(mapsetSource, "broken.qua"), "not valid yaml: [");
            var qpPath = Path.Combine(directory, "mapset.qp");
            ZipFile.CreateFromDirectory(mapsetSource, qpPath);

            var oszPath = Path.Combine(directory, "mapset.osz");
            File.WriteAllText(oszPath, "existing osz");

            var exitCode = Run(qpPath, "-v", "0");

            Assert.Equal(1, exitCode);
            Assert.Equal("existing osz", File.ReadAllText(oszPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReturnsFailureWhenNoFilesFound()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var exitCode = Run(directory, "-v", "0");

            Assert.Equal(1, exitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReturnsFailureOnInvalidVerbosity()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var quaPath = Path.Combine(directory, "map.qua");
            TestHelpers.CreateQua().Save(quaPath);

            var exitCode = Run(quaPath, "--verbosity", "4");

            Assert.Equal(1, exitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertsQuaWithNoScrollVelocityMode()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var quaPath = Path.Combine(directory, "map.qua");
            TestHelpers.CreateQua().Save(quaPath);

            var exitCode = Run(quaPath, "--scroll-velocity", "nsv", "-v", "0");

            Assert.Equal(0, exitCode);
            var osu = File.ReadAllText(Path.Combine(directory, "map.osu"));
            Assert.Contains("77,500,4,0,0,20,1,0", osu);
            Assert.DoesNotContain(",-50,", osu);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertsQuaWithSvScrollVelocityMode()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var qua = TestHelpers.CreateQua();
            qua.SliderVelocities[0].Multiplier = 20;
            var quaPath = Path.Combine(directory, "map.qua");
            qua.Save(quaPath);

            var exitCode = Run(quaPath, "--scroll-velocity", "sv", "-v", "0");

            Assert.Equal(0, exitCode);
            var osu = File.ReadAllText(Path.Combine(directory, "map.osu"));
            Assert.Contains("477,-5,0,0,0,20,0,0", osu);
            Assert.DoesNotContain("477,250,", osu);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ReturnsFailureOnInvalidScrollVelocityMode()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var quaPath = Path.Combine(directory, "map.qua");
            TestHelpers.CreateQua().Save(quaPath);

            var exitCode = Run(quaPath, "--scroll-velocity", "invalid", "-v", "0");

            Assert.Equal(1, exitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertsQuaWithNegativeScrollVelocity_WarnsOnStderr()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var qua = TestHelpers.CreateQua();
            qua.SliderVelocities[0].Multiplier = -5;
            var quaPath = Path.Combine(directory, "map.qua");
            qua.Save(quaPath);

            var originalError = Console.Error;
            using var errorWriter = new StringWriter();
            int exitCode;
            try
            {
                Console.SetError(errorWriter);
                exitCode = Run(quaPath, "-v", "0");
            }
            finally
            {
                Console.SetError(originalError);
            }

            Assert.Equal(0, exitCode);
            Assert.Contains("Negative scroll velocity", errorWriter.ToString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ConvertsValidFilesAndReturnsFailureForInvalidFile()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            TestHelpers.CreateQua().Save(Path.Combine(directory, "valid.qua"));
            File.WriteAllText(Path.Combine(directory, "invalid.qua"), "not valid yaml: [");

            var exitCode = Run(directory, "-v", "0");

            Assert.Equal(1, exitCode);
            Assert.True(File.Exists(Path.Combine(directory, "valid.osu")));
            Assert.False(File.Exists(Path.Combine(directory, "invalid.osu")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
