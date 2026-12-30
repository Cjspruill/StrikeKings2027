namespace StrikeKings.Core
{
    public enum GameplayEventType
    {
        None = 0,

        // Match lifecycle
        MatchStarted = 100,
        MatchCompleted = 101,
        MatchAborted = 102,

        // Turn and round lifecycle
        TurnStarted = 200,
        TurnCompleted = 201,
        RoundStarted = 202,
        RoundCompleted = 203,
        PhaseChanged = 204,

        // Card lifecycle
        CardDrawn = 300,
        CardPlayed = 301,
        CardDiscarded = 302,
        CardRetrieved = 303,
        CardResolved = 304,
        DeckRefreshed = 305,

        // Resources
        EnergyGained = 400,
        EnergySpent = 401,
        DurabilityGained = 402,
        DurabilityLost = 403,

        // Attack lifecycle
        AttackSequenceDeclared = 500,
        AttackSequenceCompleted = 501,
        AttackAttempted = 502,
        AttackLanded = 503,
        AttackMissed = 504,
        AttackCanceled = 505,
        AttackSequenceInterrupted = 506,
        DamageApplied = 507,

        // Effects
        EffectApplied = 600,
        EffectRefreshed = 601,
        EffectTriggered = 602,
        EffectConsumed = 603,
        EffectExpired = 604,
        EffectRemoved = 605,

        // Reactions
        ReactionWindowOffered = 700,
        ReactionWindowClaimed = 701,
        ReactionWindowDeclined = 702,
        ReactionWindowTimedOut = 703,
        ReactionWindowCanceled = 704,
        ReactionSubmitted = 705,
        ReactionResolved = 706,

        // Fighter abilities
        FighterAbilityTriggered = 800,

        // Now or Never
        NowOrNeverAttempted = 900,
        NowOrNeverSucceeded = 901,
        NowOrNeverFailed = 902
    }
}