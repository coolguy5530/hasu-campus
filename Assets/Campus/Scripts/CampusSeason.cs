using System.Linq;

namespace HasuCampus
{
    /// <summary>
    /// The season / date setting (M4, docs/campus-roadmap.md; the T key and the button on Places' map): which version of a place
    /// that comes in several loads. Stage 38 is the game's December night (学校前2512, The Buds after Snowmelt); the story's
    /// courtyard and gate sets laid on it change with the season (CampusStoryGround), stage 38 itself doesn't. Ids that
    /// don't vary (the campus, the rooms, the hubs, concrete stage and ppadv ids) pass through.
    ///
    /// The music halls are dated by the concerts the game held on them (the masterdata's livelocations names; each Fes×LIVE
    /// archive's stage, hasu-web-reader's public/data/live_index.json): 18 秋装飾Ver for 103期10月度 第2部 (2023-10-30),
    /// 19 ハロウィン for its 第1部, 22 プロジェクションマッピング for 103期12月度 (2023-12-28), 25 冬装飾Ver for 103期2月度
    /// (2024-02-29); 33 八重咲ステージ2504 for 105期OPENING！ (2025-04-30), 35 2506 for 撫子祭 (2025-06-29), 37 2510 for
    /// 竜胆祭 (2025-10-31), 39 2603 for Bloom Garden Party (2026-03-30). A month with no concert in a hall gets its
    /// undecorated version (01 音楽堂ライブステージ, 26 八重咲ステージ). The story sets come in versions named by season or
    /// time of day (the gate: spring, normal, snow night, 105期12月's event; the courtyard: day, evening, night, snow; the
    /// dorm's lounge: day and night); which month shows which is ours (docs/data-not-from-the-dump.md), the gate's and the
    /// courtyard's matched by time of day, as they meet at the school front (the snowy courtyard, by day, goes unused). The school's and
    /// the dorm's hallways (CampusHallway, #54) have one version each.
    ///
    /// Bloom Garden Party has a switch of its own beside the months (the user, 2026-12-29), on at the start: on, the 2nd
    /// hall is its stage, 39, in every month, and the field stage (M14) stands on the campus; off, the hall follows the
    /// month (March's is the undecorated 26) and there's no field stage, nor Hana Sakeba on it.
    /// </summary>
    public static class CampusSeason
    {
        public enum Season { Spring, EarlySummer, Autumn, Halloween, WinterDec, WinterFeb, SpringMar }

        public const Season Default = Season.WinterDec;

        public sealed class SeasonInfo
        {
            public Season season;
            public string label, shortLabel, ja;
            /// <summary>The 1st and 2nd halls' versions, where not the undecorated ones, and the rest (the story's sets).</summary>
            public string hall1, hall2, note;
        }

        public static readonly SeasonInfo[] All =
        {
            new SeasonInfo { season = Season.Spring, label = "April", shortLabel = "Apr", ja = "4月", hall2 = "八重咲ステージ2504", note = "day · gate in spring" },
            new SeasonInfo { season = Season.EarlySummer, label = "June", shortLabel = "Jun", ja = "6月", hall2 = "八重咲ステージ2506", note = "day" },
            new SeasonInfo { season = Season.Autumn, label = "October", shortLabel = "Oct", ja = "10月", hall1 = "秋装飾Ver", hall2 = "八重咲ステージ2510", note = "evening" },
            new SeasonInfo { season = Season.Halloween, label = "Halloween", shortLabel = "Halloween", ja = "ハロウィン", hall1 = "ハロウィン", hall2 = "八重咲ステージ2510", note = "night" },
            new SeasonInfo { season = Season.WinterDec, label = "December", shortLabel = "Dec", ja = "12月", hall1 = "プロジェクションマッピング", note = "night · gate on 105期12月's event · snow" },
            new SeasonInfo { season = Season.WinterFeb, label = "February", shortLabel = "Feb", ja = "2月", hall1 = "冬装飾Ver", note = "night · gate on a snowy night" },
            new SeasonInfo { season = Season.SpringMar, label = "March", shortLabel = "Mar", ja = "3月", note = "day · gate in spring" },
        };

        public static SeasonInfo InfoOf(Season season) => All.First(s => s.season == season);
        public static string Label(Season season) => InfoOf(season).label;
        public static string ShortLabel(Season season) => InfoOf(season).shortLabel;
        public static string JaLabel(Season season) => InfoOf(season).ja;

        /// <summary>The Bloom Garden Party switch at the start: on.</summary>
        public const bool BloomGardenPartyDefault = true;

        /// <summary>What a month shows, as the season / date list says it (with Bloom Garden Party on, not the 2nd hall's version).</summary>
        public static string Note(Season season, bool bloomGardenParty)
        {
            var s = InfoOf(season);
            return string.Join(" · ", new[] { s.hall1, bloomGardenParty ? null : s.hall2, s.note }.Where(p => !string.IsNullOrEmpty(p)));
        }

        /// <summary>Whether a season's versions are at night (the dorm's lounge, the story's courtyard on the campus).</summary>
        public static bool Night(Season s) => s == Season.Halloween || s == Season.WinterDec || s == Season.WinterFeb;

        /// <summary>The 2nd hall dressed for Bloom Garden Party (八重咲ステージ2603).</summary>
        public const string BloomGardenPartyStage = "39";

        /// <summary>Stage 38 itself: the campus's own gate, which needs no story set laid on it.</summary>
        public const string Campus38 = CampusBootstrap.Campus;

        /// <summary>Whether a logical place's version depends on the season.</summary>
        public static bool IsSeasonal(string placeId) =>
            All.SelectMany(s => new[] { Resolve(placeId, s.season, false), Resolve(placeId, s.season, true) }).Distinct().Count() > 1;

        /// <summary>Every version of a logical place: each month's, with Bloom Garden Party on and off.</summary>
        public static bool IsVersionOf(string placeId, string assetId) =>
            All.Any(s => Resolve(placeId, s.season, false) == assetId || Resolve(placeId, s.season, true) == assetId);

        /// <summary>
        /// The concrete asset (a stage number or a ppadv id) a logical place loads in a season, and with Bloom Garden Party
        /// on or off (only the 2nd hall's version depends on it).
        /// </summary>
        public static string Resolve(string placeId, Season season, bool bloomGardenParty)
        {
            switch (placeId)
            {
                case "ongakudou":
                    switch (season)
                    {
                        case Season.Autumn: return "18";
                        case Season.Halloween: return "19";
                        case Season.WinterDec: return "22";
                        case Season.WinterFeb: return "25";
                        default: return "01";
                    }
                case "dainiongakudou":
                    if (bloomGardenParty) return BloomGardenPartyStage;
                    switch (season)
                    {
                        case Season.Spring: return "33";
                        case Season.EarlySummer: return "35";
                        case Season.Autumn:
                        case Season.Halloween: return "37";
                        default: return "26";
                    }
                case "dorm_lounge": return Night(season) ? "ppadv180_lounge_night" : "ppadv171_lounge";
                // the story's gate and courtyard sets laid on the campus (CampusStoryGround), matched by their time of day
                // (the user, 2026-12-28): the night courtyard with stage 38's own gate at Halloween and in December (the
                // story's 105期12月 gate, 167, is stage 38's geometry) and with the snow-night gate in February
                case CampusStoryGround.Gate:
                    switch (season)
                    {
                        case Season.Spring:
                        case Season.SpringMar: return "ppadv164_schoolgate_spring";
                        case Season.Halloween:
                        case Season.WinterDec: return Campus38;
                        case Season.WinterFeb: return "ppadv166_schoolgate_snow_night";
                        default: return "ppadv165_schoolgate_normal";
                    }
                case CampusStoryGround.Courtyard:
                    switch (season)
                    {
                        case Season.Autumn: return "ppadv153_courtyard_evening";
                        case Season.Halloween:
                        case Season.WinterDec:
                        case Season.WinterFeb: return "ppadv154_courtyard_night";
                        default: return "ppadv139_courtyard";
                    }
                // the hubs and rooms with one version
                case "school_hall": return "ppadv141_hall";
                case "classroom": return "ppadv161_classroom";
                case "rooftop": return "ppadv169_rooftop_night";
                case "story_clubroom": return "ppadv101_clubroom";
                case "story_lessonroom": return "ppadv131_lessonroom";
                case "dorm_bath": return "ppadv111_bath";
                default: return placeId;
            }
        }
    }
}
