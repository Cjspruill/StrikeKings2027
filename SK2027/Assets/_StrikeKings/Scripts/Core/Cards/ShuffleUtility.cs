using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public static class ShuffleUtility
    {
        public static void Shuffle<T>(
            IList<T> items,
            Random random)
        {
            if (items == null)
            {
                throw new ArgumentNullException(
                    nameof(items));
            }

            if (random == null)
            {
                throw new ArgumentNullException(
                    nameof(random));
            }

            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);

                T temporary = items[i];

                items[i] = items[j];
                items[j] = temporary;
            }
        }
    }
}