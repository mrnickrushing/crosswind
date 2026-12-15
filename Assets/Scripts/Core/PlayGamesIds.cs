using System.Collections.Generic;

namespace Crosswind.Core
{
    /// <summary>
    /// Google Play Games' ids for the Game Center leaderboards and achievements, made to match them in Play Games
    /// Services project 331293896956 (docs/play/games.json, which a test keeps this in step with). Leaderboards are
    /// keyed by their Game Center id (<c>crosswind.board.*</c>), achievements by the game's own id (<c>Sim.Achievements</c>).
    /// </summary>
    public static class PlayGamesIds
    {
        public const string Project = "331293896956";

        public static readonly Dictionary<string, string> Boards = new Dictionary<string, string>
        {
            { "crosswind.board.flights", "CgkI_OGeldIJEAIQAQ" },
            { "crosswind.board.wings", "CgkI_OGeldIJEAIQAg" },
            { "crosswind.board.topdays", "CgkI_OGeldIJEAIQAw" },
        };

        public static readonly Dictionary<string, string> Achievements = new Dictionary<string, string>
        {
            { "flights_100", "CgkI_OGeldIJEAIQBA" },
            { "flights_1000", "CgkI_OGeldIJEAIQBQ" },
            { "flights_10000", "CgkI_OGeldIJEAIQBg" },
            { "flights_100000", "CgkI_OGeldIJEAIQBw" },
            { "stars_3", "CgkI_OGeldIJEAIQCA" },
            { "stars_5", "CgkI_OGeldIJEAIQCQ" },
            { "stars_7", "CgkI_OGeldIJEAIQCg" },
            { "stars_10", "CgkI_OGeldIJEAIQCw" },
            { "managers_2", "CgkI_OGeldIJEAIQDA" },
            { "managers_4", "CgkI_OGeldIJEAIQDQ" },
            { "research_5", "CgkI_OGeldIJEAIQDg" },
            { "research_15", "CgkI_OGeldIJEAIQDw" },
            { "research_26", "CgkI_OGeldIJEAIQEA" },
            { "airports_1", "CgkI_OGeldIJEAIQEQ" },
            { "airports_3", "CgkI_OGeldIJEAIQEg" },
            { "airports_5", "CgkI_OGeldIJEAIQEw" },
            { "grade_a_5", "CgkI_OGeldIJEAIQFA" },
            { "grade_a_25", "CgkI_OGeldIJEAIQFQ" },
            { "grade_a_100", "CgkI_OGeldIJEAIQFg" },
            { "cheap_fuel_3", "CgkI_OGeldIJEAIQFw" },
            { "cheap_fuel_20", "CgkI_OGeldIJEAIQGA" },
            { "resurface_3", "CgkI_OGeldIJEAIQGQ" },
            { "resurface_15", "CgkI_OGeldIJEAIQGg" },
            { "checks_5", "CgkI_OGeldIJEAIQGw" },
            { "checks_40", "CgkI_OGeldIJEAIQHA" },
            { "contracts_5", "CgkI_OGeldIJEAIQHQ" },
            { "contracts_25", "CgkI_OGeldIJEAIQHg" },
            { "contracts_100", "CgkI_OGeldIJEAIQHw" },
            { "full_marks_10", "CgkI_OGeldIJEAIQIA" },
            { "rep_trusted", "CgkI_OGeldIJEAIQIQ" },
            { "rep_flagship", "CgkI_OGeldIJEAIQIg" },
            { "incidents_10", "CgkI_OGeldIJEAIQIw" },
            { "incidents_50", "CgkI_OGeldIJEAIQJA" },
            { "class_c", "CgkI_OGeldIJEAIQJQ" },
            { "class_e", "CgkI_OGeldIJEAIQJg" },
        };
    }
}
