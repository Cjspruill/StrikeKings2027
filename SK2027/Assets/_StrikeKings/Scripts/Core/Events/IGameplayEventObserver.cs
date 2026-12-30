namespace StrikeKings.Core
{
    public interface IGameplayEventObserver
    {
        void OnGameplayEvent(GameplayEvent gameplayEvent);
    }
}