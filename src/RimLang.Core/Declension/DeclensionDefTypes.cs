namespace RimLang.Core.Declension;

/// <summary>
/// Типы Def, названия которых игра склоняет по падежам и родам (файлы WordInfo).
/// </summary>
public static class DeclensionDefTypes
{
    public static IReadOnlyList<string> All { get; } =
    [
        "AbilityDef", "BodyDef", "BodyPartDef", "BodyPartGroupDef", "ChemicalDef", "FactionDef", "HediffDef",
        "MemeDef", "MentalBreakDef", "MentalFitDef", "MentalStateDef", "OrderedTakeGroupDef", "PawnCapacityDef",
        "PawnKindDef", "ScenarioDef", "SitePartDef", "SkillDef", "StyleCategoryDef", "ThingDef", "ToolCapacityDef",
        "WorldObjectDef", "XenotypeDef"
    ];
}
