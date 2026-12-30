using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StrikeKings.Core
{
    // Versioned snapshot of gameplay-relevant definition values, not an
    // asset GUID, build attestation, or executable/rules-code hash. Uses
    // explicit fields only; no Unity instance IDs, artwork or live state.
    internal static class GameplayContentFingerprint
    {
        public const string Prefix = "skcf1:";
        private const int MaximumDefinitions = 4096;
        private const int MaximumTextLength = 256;

        internal sealed class Evidence
        {
            internal string DatabaseRevision { get; }
            internal string CatalogDigest { get; }
            internal string PlayerOneDigest { get; }
            internal string PlayerTwoDigest { get; }
            internal string Fingerprint { get; }

            internal Evidence(string revision, string catalog, string first, string second)
            {
                DatabaseRevision = revision;
                CatalogDigest = catalog;
                PlayerOneDigest = first;
                PlayerTwoDigest = second;
                // Seat, seed, difficulty and input are independent analytics
                // dimensions. Reversing the same pair retains content identity.
                var fighters = new[] { first, second };
                Array.Sort(fighters, StringComparer.Ordinal);
                Fingerprint = Prefix + Hash(w =>
                {
                    w.Write("match-content-v1"); w.Write(catalog);
                    w.Write(fighters[0]); w.Write(fighters[1]);
                });
            }
        }

        public static bool TryCreate(MatchSettings settings, out string fingerprint)
        {
            fingerprint = null;
            if (!TryRead(settings, out var evidence)) return false;
            fingerprint = evidence.Fingerprint;
            return true;
        }

        internal static bool TryRead(MatchSettings settings, out Evidence evidence)
        {
            evidence = null;
            if (settings == null) return false;
            try
            {
                var database = settings.CardDatabase;
                if (ReferenceEquals(database, null) || !ValidText(database.DataRevision))
                    return false;
                var revision = database.DataRevision;
                var catalog = Hash(w => WriteCatalog(w, database, settings.EffectDefinitionCatalog, revision));
                var first = Hash(w => WriteFighter(w, settings.PlayerOneFighter));
                var second = Hash(w => WriteFighter(w, settings.PlayerTwoFighter));
                evidence = new Evidence(revision, catalog, first, second);
                return true;
            }
            catch
            {
                // Optional provenance is fail-closed, never a gameplay fault.
                // In particular an unavailable or malformed definition is not
                // assigned a fabricated digest.
                return false;
            }
        }

        private static bool ValidText(string value) =>
            !string.IsNullOrWhiteSpace(value) && value.Length <= MaximumTextLength &&
            string.Equals(value, value.Trim(), StringComparison.Ordinal);

        internal static bool IsValidRevision(string value) => ValidText(value);

        public static bool IsValid(string value)
        {
            if (value == null || value.Length != Prefix.Length + 64 ||
                !value.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            for (int i = Prefix.Length; i < value.Length; i++)
                if (!((value[i] >= '0' && value[i] <= '9') ||
                      (value[i] >= 'a' && value[i] <= 'f'))) return false;
            return true;
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidOperationException("Missing or invalid content definition.");
        }

        private static string Hash(Action<BinaryWriter> write)
        {
            using var bytes = new MemoryStream();
            // BinaryWriter encodes fixed-width integers little endian and
            // UTF-8 strings with an unambiguous byte length prefix.
            using (var writer = new BinaryWriter(bytes, new UTF8Encoding(false, true), true))
            {
                write(writer);
                writer.Flush();
            }
            bytes.Position = 0;
            using var sha = SHA256.Create();
            var digest = sha.ComputeHash(bytes);
            return BitConverter.ToString(digest).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void WriteCatalog(BinaryWriter w, CardDatabase database,
            EffectDefinitionCatalog effects, string revision)
        {
            w.Write("catalog-v1"); w.Write(revision);
            var cards = database.ActiveCards;
            Require(cards != null && cards.Count > 0 && cards.Count <= MaximumDefinitions);
            Require(cards.All(c => !ReferenceEquals(c, null) && ValidText(c.CardId)));
            Require(cards.Select(c => c.CardId).Distinct(StringComparer.Ordinal).Count() == cards.Count);
            w.Write(cards.Count);
            foreach (var card in cards.OrderBy(c => c.CardId, StringComparer.Ordinal))
                WriteCard(w, card);

            // The deck initializer uses manifest order before shuffling.
            // Preserve that order rather than sorting it away.
            w.Write(StrikeKingsDeckManifest.RulesRevision);
            var rules = StrikeKingsDeckManifest.CreateRules().Rules;
            w.Write(rules.Count);
            foreach (var rule in rules)
            {
                w.Write(rule.CardId);
                w.Write((int)rule.CardType);
                w.Write(rule.RequiredCount);
            }

            // A missing optional legacy catalog is distinguishable from an
            // actual empty or populated catalog. Never hash excluded backlog.
            w.Write(!ReferenceEquals(effects, null));
            if (!ReferenceEquals(effects, null))
            {
                var definitions = effects.Definitions;
                Require(definitions != null && definitions.Count <= MaximumDefinitions);
                Require(definitions.All(d => !ReferenceEquals(d, null) && d.IsValidDefinition));
                var ordered = definitions.OrderBy(d => (int)d.Special)
                    .ThenBy(d => (int)d.Finisher).ThenBy(d => (int)d.Choice).ToArray();
                Require(ordered.Select(d => ((int)d.Special, (int)d.Finisher, (int)d.Choice))
                    .Distinct().Count() == ordered.Length);
                w.Write(ordered.Length);
                foreach (var d in ordered)
                {
                    w.Write((int)d.Special); w.Write((int)d.Finisher); w.Write((int)d.Choice);
                    w.Write((int)d.Lifetime); w.Write((int)d.Group);
                }
            }

            foreach (var difficulty in new[] { AIDifficulty.Easy, AIDifficulty.Medium, AIDifficulty.Hard })
            {
                var profile = AIDifficultyProfile.GetDefault(difficulty);
                w.Write((int)profile.Difficulty); w.Write(profile.MaximumCommittedOrdinaryAttacks);
                w.Write(profile.PlanningDepth); w.Write(profile.EnergyManagementWeight);
                w.Write(profile.SpecialEvaluationWeight); w.Write(profile.ReactionEvaluationWeight);
                w.Write(profile.RiskEvaluationWeight);
            }
        }

        private static void WriteCard(BinaryWriter w, CardData card)
        {
            w.Write(card.CardId); w.Write((int)card.CardType);
            switch (card)
            {
                case AttackCardData attack:
                    w.Write(attack.EnergyCost); w.Write(attack.Accuracy); w.Write(attack.Damage);
                    w.Write((int)attack.EligibleTiers); w.Write((int)attack.Classification);
                    w.Write((int)attack.FinisherType); break;
                case SpecialCardData special:
                    w.Write((int)special.SpecialType); w.Write((int)special.Triggers);
                    w.Write(special.EnergyCost); break;
                case EnergyCardData energy:
                    w.Write(energy.EnergyValue); break;
                case NowOrNeverCardData never:
                    w.Write(never.MinimumEnergy); w.Write(never.ConsumesAllEnergy); break;
                default:
                    throw new InvalidOperationException("Unknown card data type.");
            }
        }

        private static void WriteFighter(BinaryWriter w, FighterData fighter)
        {
            Require(!ReferenceEquals(fighter, null) && ValidText(fighter.FighterId));
            w.Write("fighter-v1"); w.Write(fighter.FighterId); w.Write((int)fighter.FighterType);
            w.Write(fighter.StartingDurability); w.Write(fighter.MaxDurability);
            w.Write((int)fighter.AbilityType);
        }
    }
}
