using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    internal sealed class GameplayEventObserverRegistry
    {
        private readonly List<IGameplayEventObserver>
            observers = new List<IGameplayEventObserver>();

        internal int Count => observers.Count;

        internal bool HasObservers => Count > 0;

        internal bool Register(
            IGameplayEventObserver observer)
        {
            ValidateObserver(observer);

            if (IndexOf(observer) >= 0)
                return false;

            observers.Add(observer);

            return true;
        }

        internal bool Unregister(
            IGameplayEventObserver observer)
        {
            ValidateObserver(observer);

            int index = IndexOf(observer);

            if (index < 0)
                return false;

            observers.RemoveAt(index);

            return true;
        }

        internal bool Contains(
            IGameplayEventObserver observer)
        {
            ValidateObserver(observer);

            return IndexOf(observer) >= 0;
        }

        internal void Clear()
        {
            observers.Clear();
        }

        internal IReadOnlyList<IGameplayEventObserver>
            CreateSnapshot()
        {
            return Array.AsReadOnly(
                observers.ToArray());
        }

        private int IndexOf(
            IGameplayEventObserver observer)
        {
            for (int i = 0; i < observers.Count; i++)
            {
                if (ReferenceEquals(
                    observers[i],
                    observer))
                {
                    return i;
                }
            }

            return -1;
        }

        private static void ValidateObserver(
            IGameplayEventObserver observer)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(
                    nameof(observer));
            }
        }
    }
}