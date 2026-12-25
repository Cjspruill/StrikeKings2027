namespace StrikeKings.Core
{
    public enum DeckRefreshStatus
    {
        NoDrawDemand = 0,
        PlayerDefeated = 1,
        DeckNotEmpty = 2,
        DiscardEmpty = 3,
        Eligible = 4
    }
}