using System;
using osu.Framework.Platform;
using osu.Game.Database;
using osu.Game.Rulesets.BmsRuleset.Gameplay.DifficultyTable;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;
using osu.Game.Rulesets.BmsRuleset.IO;
using DifficultyNameUpdater = osu.Game.Rulesets.BmsRuleset.Gameplay.DifficultyTable.DifficultyNameUpdater;

namespace osu.Game.Rulesets.BmsRuleset;

internal static class BmsRulesetRuntime
{
    internal static event Action? DifficultyTablesChanged;
    internal static event Action? CourseResultsChanged;

    internal static BmsRulesetConfigManager? ConfigManager
    {
        get;
        set
        {
            field = value;
            if (value == null)
                CourseResults = null;
        }
    }

    internal static BmsCourseResultStore? CourseResults
    {
        get;
        private set
        {
            if (ReferenceEquals(field, value))
                return;

            field = value;
            CourseResultsChanged?.Invoke();
        }
    }

    internal static DifficultyTableStore? DifficultyTableStore
    {
        get => difficultyTableStore;
        set
        {
            if (ReferenceEquals(difficultyTableStore, value))
                return;

            if (difficultyTableStore != null)
                difficultyTableStore.TablesChanged -= syncCourses;

            difficultyTableStore = value;

            if (difficultyTableStore != null)
                difficultyTableStore.TablesChanged += syncCourses;

            syncCourses();
        }
    }

    private static DifficultyTableStore? difficultyTableStore;

    internal static BmsCourseCatalog CourseCatalog { get; } = new();

    internal static BmsVisualOffsetSuggestionStore VisualOffsetSuggestions { get; } = new();

    internal static BmsReferenceBpmMode CurrentReferenceBpmMode =>
        ConfigManager?.Get<BmsReferenceBpmMode>(BmsRulesetSetting.ReferenceBpmMode) ?? BmsReferenceBpmMode.MainBpm;

    internal static bool UseDedicatedPreviewAudio =>
        ConfigManager?.Get<bool>(BmsRulesetSetting.UseDedicatedPreviewAudio) ?? true;

    internal static void EnsureDifficultyTableStore(Storage storage, RealmAccess realm)
    {
        if (ConfigManager != null)
        {
            var courseResultsDirectory = BmsStorage.GetFullPath(storage, BmsStorage.COURSE_RESULTS_DIRECTORY);
            if (CourseResults == null || !string.Equals(CourseResults.StorageDirectory, courseResultsDirectory, StringComparison.OrdinalIgnoreCase))
                CourseResults = new BmsCourseResultStore(courseResultsDirectory);
        }

        if (DifficultyTableStore != null || ConfigManager == null || CourseCatalog.Courses.Count > 0)
            return;

        InitialiseDifficultyTableStore(storage, realm, ConfigManager);
    }

    internal static void InitialiseDifficultyTableStore(Storage storage, RealmAccess? realm, BmsRulesetConfigManager config)
    {
        var cacheDirectory = BmsStorage.GetFullPath(storage, BmsStorage.DIFFICULTY_TABLES_DIRECTORY);
        var collectionSyncManager = new CollectionSyncManager(config);
        var store = new DifficultyTableStore(config, cacheDirectory, collectionSyncManager, realm);
        if (realm != null)
            store.DifficultyNameUpdater = new DifficultyNameUpdater(realm, store);
        DifficultyTableStore = store;
        store.LoadPersistedTables();
    }

    private static void syncCourses()
    {
        CourseCatalog.Replace(BmsCourseTableConverter.Convert(difficultyTableStore?.Tables ?? []));
        DifficultyTablesChanged?.Invoke();
    }
}
