using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class EffectDefinitionLookup
    {
        private readonly Dictionary<
            (SpecialType, FightOrFlightChoice), EffectData>
            specials = new Dictionary<
                (SpecialType, FightOrFlightChoice), EffectData>();

        private readonly Dictionary<FinisherType, EffectData>
            finishers =
                new Dictionary<FinisherType, EffectData>();

        public int SpecialDefinitionCount =>
            specials.Count;

        public int FinisherDefinitionCount =>
            finishers.Count;

        public int DefinitionCount =>
            SpecialDefinitionCount +
            FinisherDefinitionCount;

        internal EffectDefinitionLookup(
            IReadOnlyList<EffectData> definitions)
        {
            if (definitions == null)
            {
                throw new ArgumentNullException(
                    nameof(definitions));
            }

            for (int i = 0; i < definitions.Count; i++)
            {
                EffectData definition =
                    definitions[i];

                if (definition == null ||
                    !definition.IsValidDefinition)
                {
                    throw new InvalidOperationException(
                        $"Invalid effect definition at index {i}.");
                }

                switch (definition.Group)
                {
                    case EffectGroup.Special:

                        RegisterSpecial(definition);

                        break;

                    case EffectGroup.Finisher:

                        RegisterFinisher(definition);

                        break;

                    default:

                        throw new InvalidOperationException(
                            $"Unsupported effect group at index {i}.");
                }
            }

            ValidateRequiredDefinitions();
        }

        public bool TryGetSpecialDefinition(
            SpecialType special,
            FightOrFlightChoice choice,
            out EffectData definition)
        {
            if (specials.TryGetValue(
                    (special, choice),
                    out EffectData candidate) &&
                candidate != null &&
                candidate.IsValidDefinition &&
                candidate.Group == EffectGroup.Special &&
                candidate.Special == special &&
                candidate.Choice == choice)
            {
                definition = candidate;

                return true;
            }

            definition = null;

            return false;
        }

        public bool TryGetFinisherDefinition(
            FinisherType finisher,
            out EffectData definition)
        {
            if (finishers.TryGetValue(
                    finisher,
                    out EffectData candidate) &&
                candidate != null &&
                candidate.IsValidDefinition &&
                candidate.Group == EffectGroup.Finisher &&
                candidate.Finisher == finisher)
            {
                definition = candidate;

                return true;
            }

            definition = null;

            return false;
        }

        private void RegisterSpecial(
            EffectData definition)
        {
            var key =
                (definition.Special, definition.Choice);

            if (specials.ContainsKey(key))
            {
                throw new InvalidOperationException(
                    $"Duplicate Special definition: " +
                    $"{definition.Special}, " +
                    $"{definition.Choice}.");
            }

            specials.Add(
                key,
                definition);
        }

        private void RegisterFinisher(
            EffectData definition)
        {
            if (finishers.ContainsKey(
                definition.Finisher))
            {
                throw new InvalidOperationException(
                    $"Duplicate Finisher definition: " +
                    $"{definition.Finisher}.");
            }

            finishers.Add(
                definition.Finisher,
                definition);
        }

        private void ValidateRequiredDefinitions()
        {
            foreach (SpecialType special in
                Enum.GetValues(typeof(SpecialType)))
            {
                if (special == SpecialType.None ||
                    special == SpecialType.Taunt)
                {
                    continue;
                }

                if (special == SpecialType.FightOrFlight)
                {
                    RequireSpecial(
                        special,
                        FightOrFlightChoice.Fight);

                    RequireSpecial(
                        special,
                        FightOrFlightChoice.Flight);

                    continue;
                }

                RequireSpecial(
                    special,
                    FightOrFlightChoice.None);
            }

            foreach (FinisherType finisher in
                Enum.GetValues(typeof(FinisherType)))
            {
                if (finisher == FinisherType.None)
                    continue;

                if (!finishers.ContainsKey(finisher))
                {
                    throw new InvalidOperationException(
                        $"Missing Finisher definition: " +
                        $"{finisher}.");
                }
            }
        }

        private void RequireSpecial(
            SpecialType special,
            FightOrFlightChoice choice)
        {
            if (!specials.ContainsKey(
                (special, choice)))
            {
                throw new InvalidOperationException(
                    $"Missing Special definition: " +
                    $"{special}, {choice}.");
            }
        }
    }
}