using System;

namespace StrikeKings.Core
{
    [Flags]
    public enum AttackTier
    {
        None = 0,
        Tier1 = 1 << 0,
        Tier2 = 1 << 1,
        Tier3 = 1 << 2
    }
}