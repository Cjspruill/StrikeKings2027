namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal EffectResolver Effects { get; }

        internal SpecialCardResolver SpecialCards { get; }

        internal FinisherEffectResolver FinisherEffects { get; }

        internal EffectDefinitionLookup EffectDefinitions
        {
            get;
        }

        public bool HasEffectDefinitions =>
            EffectDefinitions != null;

        internal bool TryGetSpecialEffectDefinition(
            SpecialType special,
            FightOrFlightChoice choice,
            out EffectData definition)
        {
            definition = null;

            return EffectDefinitions != null &&
                   EffectDefinitions.TryGetSpecialDefinition(
                       special,
                       choice,
                       out definition);
        }

        internal bool TryGetFinisherEffectDefinition(
            FinisherType finisher,
            out EffectData definition)
        {
            definition = null;

            return EffectDefinitions != null &&
                   EffectDefinitions.TryGetFinisherDefinition(
                       finisher,
                       out definition);
        }
    }
}