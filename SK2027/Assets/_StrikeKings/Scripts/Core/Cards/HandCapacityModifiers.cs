using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class HandCapacityModifiers
    {
        private readonly Dictionary<string, int> modifiers =
            new(StringComparer.Ordinal);

        public int Count =>
            modifiers.Count;

        public long TotalModifier
        {
            get
            {
                long total = 0;

                foreach (int value in modifiers.Values)
                {
                    total += value;
                }

                return total;
            }
        }

        internal void SetModifier(
            string sourceId,
            int amount)
        {
            ValidateSourceId(sourceId);

            if (amount == 0)
            {
                modifiers.Remove(sourceId);
                return;
            }

            modifiers[sourceId] = amount;
        }

        internal bool RemoveModifier(string sourceId)
        {
            ValidateSourceId(sourceId);

            return modifiers.Remove(sourceId);
        }

        public bool HasModifier(string sourceId)
        {
            ValidateSourceId(sourceId);

            return modifiers.ContainsKey(sourceId);
        }

        public bool TryGetModifier(
            string sourceId,
            out int amount)
        {
            ValidateSourceId(sourceId);

            return modifiers.TryGetValue(
                sourceId,
                out amount);
        }

        internal void Clear()
        {
            modifiers.Clear();
        }

        public int CalculateEffectiveLimit(
            int baseLimit)
        {
            if (baseLimit < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(baseLimit));
            }

            long effectiveLimit =
                baseLimit + TotalModifier;

            return (int)Math.Max(
                0L,
                Math.Min(
                    int.MaxValue,
                    effectiveLimit));
        }

        private static void ValidateSourceId(
            string sourceId)
        {
            if (string.IsNullOrWhiteSpace(sourceId))
            {
                throw new ArgumentException(
                    "Modifier source ID is required.",
                    nameof(sourceId));
            }
        }
    }
}