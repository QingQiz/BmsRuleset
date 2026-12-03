using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Filter;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
// osu!framework generates dependency injection code into the other part.
// ReSharper disable once PartialTypeWithSinglePart
public partial class TestSceneBmsStorageMigration : OsuGameTestScene
{
    private bool seedLegacyFiles;

    public override void SetUpSteps()
    {
    }

    protected override TestOsuGame CreateTestGame()
    {
        if (seedLegacyFiles)
            _ = new BmsSongSelectDifficultyCache(LocalStorage.GetFullPath("bms-song-select-difficulty.bin"));

        return base.CreateTestGame();
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestStartupOnlyNotifiesWhenFilesMove(bool hasLegacyFiles)
    {
        AddStep("choose whether storage has legacy files", () => seedLegacyFiles = hasLegacyFiles);
        CreateNewGame();
        ConfirmAtMainMenu();
        AddUntilStep("notifications are loaded", () => Game.Notifications.IsLoaded);
        AddAssert("storage migrated to version 1", () => LocalStorage.Exists("bms/storage-version"));
        AddAssert("legacy cache moved when present", () => LocalStorage.Exists("bms/song-select-difficulty.bin"), () => Is.EqualTo(hasLegacyFiles));
        if (hasLegacyFiles)
            AddUntilStep("migration notification posted", () => migrationNotifications() > 0);
        AddAssert("one notification for an actual migration", migrationNotifications, () => Is.EqualTo(hasLegacyFiles ? 1 : 0));
    }

    private int migrationNotifications() =>
        Game.Notifications.AllNotifications.Count(notification => notification.Text.Equals(BmsStrings.StorageMigrated));
}
