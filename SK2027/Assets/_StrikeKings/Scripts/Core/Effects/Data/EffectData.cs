using UnityEngine;

namespace StrikeKings.Core
{
    [CreateAssetMenu(
        fileName = "NewEffect",
        menuName = "Strike Kings/Effects/Effect")]
    public sealed class EffectData : ScriptableObject
    {
        [Header("Effect Identity")]
        [SerializeField] private SpecialType specialType;
        [SerializeField] private FinisherType finisherType;

        [Header("Conditional Effect")]
        [SerializeField]
        private FightOrFlightChoice fightOrFlightChoice;

        public SpecialType Special => specialType;

        public FinisherType Finisher => finisherType;

        public FightOrFlightChoice Choice =>
            fightOrFlightChoice;

        public EffectLifetime Lifetime =>
            ResolveLifetime();

        public bool IsValidDefinition =>
            Lifetime != EffectLifetime.None;

        public EffectGroup Group
        {
            get
            {
                if (!IsValidDefinition)
                    return EffectGroup.None;

                return specialType != SpecialType.None
                    ? EffectGroup.Special
                    : EffectGroup.Finisher;
            }
        }

        public bool IsImmediate =>
            Lifetime == EffectLifetime.Immediate;

        private EffectLifetime ResolveLifetime()
        {
            bool hasSpecial =
                specialType != SpecialType.None;

            bool hasFinisher =
                finisherType != FinisherType.None;

            // An effect must belong to exactly one group.
            if (hasSpecial == hasFinisher)
                return EffectLifetime.None;

            if (hasSpecial)
                return ResolveSpecialLifetime();

            return ResolveFinisherLifetime();
        }

        private EffectLifetime ResolveSpecialLifetime()
        {
            if (specialType ==
                SpecialType.FightOrFlight)
            {
                return fightOrFlightChoice switch
                {
                    FightOrFlightChoice.Fight =>
                        EffectLifetime
                            .NextEligibleOwnerAttackPhaseEnd,

                    FightOrFlightChoice.Flight =>
                        EffectLifetime.Immediate,

                    _ => EffectLifetime.None
                };
            }

            // Other Specials cannot contain a
            // Fight or Flight selection.
            if (fightOrFlightChoice !=
                FightOrFlightChoice.None)
            {
                return EffectLifetime.None;
            }

            return specialType switch
            {
                SpecialType.BiteDown =>
                    EffectLifetime.ProtectedChainOrRoundEnd,

                SpecialType.Evade or
                SpecialType.Block or
                SpecialType.PerfectBlock =>
                    EffectLifetime.CurrentAttackEnd,

                SpecialType.DigDeep or
                SpecialType.SecondWind =>
                    EffectLifetime.Immediate,

                SpecialType.DeepBreath =>
                    EffectLifetime.CurrentTurnEnd,

                SpecialType.Intimidate =>
                    EffectLifetime.RoundEnd,

                SpecialType.SideStep or
                SpecialType.Calculate or
                SpecialType.AdrenalineRush =>
                    EffectLifetime
                        .NextEligibleOwnerAttackPhaseEnd,

                SpecialType.Flow or
                SpecialType.BurnOut =>
                    EffectLifetime.CurrentAttackPhaseEnd,

                // None, Taunt and unsupported values.
                _ => EffectLifetime.None
            };
        }

        private EffectLifetime ResolveFinisherLifetime()
        {
            if (fightOrFlightChoice !=
                FightOrFlightChoice.None)
            {
                return EffectLifetime.None;
            }

            return finisherType switch
            {
                FinisherType.Staggered or
                FinisherType.Rocked or
                FinisherType.Stunned =>
                    EffectLifetime.NextAffectedAttackPhaseEnd,

                FinisherType.Confused or
                FinisherType.Drained or
                FinisherType.Paralyzed =>
                    EffectLifetime.NextAffectedTurnEnd,

                FinisherType.Dazed or
                FinisherType.Winded =>
                    EffectLifetime.Immediate,

                _ => EffectLifetime.None
            };
        }
    }
}