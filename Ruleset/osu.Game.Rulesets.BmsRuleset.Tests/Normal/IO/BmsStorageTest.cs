using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Rulesets.BmsRuleset.IO;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.IO;

[TestFixture]
public class BmsStorageTest
{
    [Test]
    public void TestMigrationMovesOwnedFilesAndPreservesConflictsAcrossStarts()
    {
        using var storage = new TemporaryNativeStorage($"bms-storage-{Guid.NewGuid():N}");
        var table = new string('a', 64) + ".json";
        const string course = "course-result.json";
        const string native = "bms-ffmpeg.0123456789abcdef.dll";
        const string cache = "bms-song-select-difficulty.bin";
        write($"difficulty-tables/{table}", "downloaded table");
        write("difficulty-tables/my-table.json", "local table");
        write($"bms-course-results/{course}", "course result");
        write(cache, "old ratings");
        write("bms/song-select-difficulty.bin", "new ratings");
        write("bms/practice/settings.json", "practice");
        write("logs/123.bms.log", "BMS diagnostics");
        write("logs/123.runtime.log", "osu! diagnostics");
        write($"temp/{native}", "native cache");

        var tempDirectory = storage.GetFullPath("temp");
        Assert.That(BmsStorage.Migrate(storage, tempDirectory), Is.True);
        Assert.That(BmsStorage.Migrate(storage, tempDirectory), Is.False);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read($"bms/difficulty-tables/{table}"), Is.EqualTo("downloaded table"));
            Assert.That(read($"bms/course-results/{course}"), Is.EqualTo("course result"));
            Assert.That(read("bms/logs/123.bms.log"), Is.EqualTo("BMS diagnostics"));
            Assert.That(read($"bms/ffmpeg/{native}"), Is.EqualTo("native cache"));
            Assert.That(read("bms/song-select-difficulty.bin"), Is.EqualTo("new ratings"));
            Assert.That(File.ReadAllText(Directory.GetFiles(storage.GetFullPath("bms/legacy"), "*.bin", SearchOption.AllDirectories).Single()),
                Is.EqualTo("old ratings"));
            Assert.That(read("bms/practice/settings.json"), Is.EqualTo("practice"));
            Assert.That(read("difficulty-tables/my-table.json"), Is.EqualTo("local table"));
            Assert.That(read("logs/123.runtime.log"), Is.EqualTo("osu! diagnostics"));
            Assert.That(storage.Exists($"difficulty-tables/{table}"), Is.False);
            Assert.That(storage.ExistsDirectory("bms-course-results"), Is.False);
            Assert.That(storage.Exists(cache), Is.False);
            Assert.That(storage.Exists("logs/123.bms.log"), Is.False);
            Assert.That(storage.ExistsDirectory("temp"), Is.False);
            Assert.That(read("bms/storage-version"), Is.EqualTo("1"));
        }

        void write(string path, string value) => File.WriteAllText(storage.GetFullPath(path, true), value);

        string read(string path) => File.ReadAllText(storage.GetFullPath(path));
    }

    [Test]
    public void TestFailedMigrationResumesWithoutAdvancingTheVersion()
    {
        using var storage = new TemporaryNativeStorage($"bms-storage-{Guid.NewGuid():N}");
        var table = new string('a', 64) + ".json";
        File.WriteAllText(storage.GetFullPath($"difficulty-tables/{table}", true), "{}");
        File.WriteAllText(storage.GetFullPath("bms-course-results/result.json", true), "{}");
        File.WriteAllText(storage.GetFullPath("bms/course-results", true), "blocked");
        var tempDirectory = storage.GetFullPath("temp");

        Assert.That(BmsStorage.Migrate(storage, tempDirectory), Is.True);

        Assert.That(storage.Exists($"bms/difficulty-tables/{table}"), Is.True);
        Assert.That(storage.Exists("bms-course-results/result.json"), Is.True);
        Assert.That(storage.Exists("bms/storage-version"), Is.False);

        storage.Delete("bms/course-results");
        Assert.That(BmsStorage.Migrate(storage, tempDirectory), Is.True);

        Assert.That(storage.Exists($"bms/difficulty-tables/{table}"), Is.True);
        Assert.That(storage.Exists("bms/course-results/result.json"), Is.True);
        Assert.That(storage.ExistsDirectory("bms/legacy"), Is.False);
        Assert.That(File.ReadAllText(storage.GetFullPath("bms/storage-version")), Is.EqualTo("1"));
    }

    [TestCase("1")]
    [TestCase("5")]
    [TestCase("invalid")]
    public void TestExistingVersionDoesNotReapplyAnEarlierMigration(string version)
    {
        using var storage = new TemporaryNativeStorage($"bms-storage-{Guid.NewGuid():N}");
        var versionFile = storage.GetFullPath("bms/storage-version", true);
        File.WriteAllText(versionFile, version);
        File.WriteAllText(storage.GetFullPath("bms-song-select-difficulty.bin"), "old cache");

        Assert.That(BmsStorage.Migrate(storage, storage.GetFullPath("temp")), Is.False);

        Assert.That(File.ReadAllText(versionFile), Is.EqualTo(version));
        Assert.That(storage.Exists("bms-song-select-difficulty.bin"), Is.True);
        Assert.That(storage.Exists("bms/song-select-difficulty.bin"), Is.False);
    }
}
