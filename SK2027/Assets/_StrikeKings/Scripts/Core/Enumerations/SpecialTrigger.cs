using System;

namespace StrikeKings.Core
{
    [Flags]
    public enum SpecialTrigger
    {
        None = 0,
        OwnTurn = 1 << 0,
        AttackDeclared = 1 << 1,
        BeforeAttackResolution = 1 << 2,
        AfterAttackResolution = 1 << 3,
        BeforeDamage = 1 << 4,
        AfterDamage = 1 << 5,
        BeforeDefeat = 1 << 6
    }
}