namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool IsCurrentSpecialTimingSession(
            AttackChainResolutionSession session)
        {
            return Match.IsResolving &&
                   TryValidateAttackExpirationSession(
                       session,
                       out _);
        }

        internal bool IsCurrentSpecialTimingExecution(
            AttackChainResolutionSession session,
            AttackAttemptExecution execution)
        {
            return session != null &&
                   execution != null &&
                   ReferenceEquals(
                       session.CurrentExecution,
                       execution) &&
                   TryValidateSingleUseContext(
                       session,
                       execution.Context,
                       out _);
        }
    }
}