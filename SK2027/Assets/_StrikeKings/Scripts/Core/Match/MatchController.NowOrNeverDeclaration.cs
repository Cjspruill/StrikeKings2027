namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        internal bool CanDeclareNowOrNever(
            int playerId,
            int cardInstanceId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return NowOrNeverValidation
                .ValidateDeclaration(
                    playerId,
                    cardInstanceId)
                .IsValid;
        }
    }
}
