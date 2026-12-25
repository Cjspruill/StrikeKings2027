namespace StrikeKings.Core
{
    public static class StrikeKingsDeckManifest
    {
        public const string RulesRevision = "1.1";

        public const int RequiredDeckSize = 125;
        public const int RequiredUniqueCards = 46;

        public const int RequiredAttackCards = 66;
        public const int RequiredEnergyCards = 40;
        public const int RequiredSpecialCards = 14;
        public const int RequiredNowOrNeverCards = 5;

        public static DeckCompositionRules CreateRules()
        {
            return new DeckCompositionRules(
                new DeckCompositionRule[]
                {
                    // Tier 1 base group — 38 cards

                    Attack("front_kick", 4),
                    Attack("pendulum_kick", 3),
                    Attack("back_fist", 3),
                    Attack("hook_kick", 4),
                    Attack("side_kick", 4),
                    Attack("jab", 4),
                    Attack("lead_hook", 4),
                    Attack("lead_uppercut", 4),
                    Attack("push_kick", 3),
                    Attack("lead_elbow", 2),
                    Attack("cross", 3),

                    // Tier 2 base group — 20 cards

                    Attack("lead_hammer_fist", 2),
                    Attack("round_kick", 2),
                    Attack("teep", 2),
                    Attack("superman_punch", 2),
                    Attack("axe_kick", 2),
                    Attack("rear_hook", 1),
                    Attack("rear_uppercut", 2),
                    Attack("switch_round_kick", 2),
                    Attack("rear_hammer_fist", 1),
                    Attack("overhand_right", 2),
                    Attack("rear_elbow", 2),

                    // Tier 3 base group — 8 cards

                    Attack("wheel_kick", 1),
                    Attack("tornado_kick", 1),
                    Attack("haymaker", 1),
                    Attack("flying_knee", 1),
                    Attack("turning_side_kick", 1),
                    Attack("spinning_hook_kick", 1),
                    Attack("liver_blow", 1),
                    Attack("question_mark_kick", 1),

                    // Energy — 40 cards

                    new DeckCompositionRule(
                        "energy",
                        CardType.Energy,
                        RequiredEnergyCards),

                    // Regular Specials — 14 cards

                    Special("bite_down"),
                    Special("evade"),
                    Special("block"),
                    Special("dig_deep"),
                    Special("deep_breath"),
                    Special("perfect_block"),
                    Special("intimidate"),
                    Special("fight_or_flight"),
                    Special("side_step"),
                    Special("flow"),
                    Special("calculate"),
                    Special("adrenaline_rush"),
                    Special("burn_out"),
                    Special("second_wind"),

                    // Now or Never — 5 cards

                    new DeckCompositionRule(
                        "now_or_never",
                        CardType.NowOrNever,
                        RequiredNowOrNeverCards)
                });
        }

        private static DeckCompositionRule Attack(
            string cardId,
            int quantity)
        {
            return new DeckCompositionRule(
                cardId,
                CardType.Attack,
                quantity);
        }

        private static DeckCompositionRule Special(
            string cardId)
        {
            return new DeckCompositionRule(
                cardId,
                CardType.Special,
                1);
        }
    }
}