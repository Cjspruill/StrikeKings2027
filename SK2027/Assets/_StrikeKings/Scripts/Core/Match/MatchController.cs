namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public MatchState Match { get; }

        public TurnManager TurnManager { get; }

        public PhaseManager PhaseManager { get; }

        public VictoryResolver VictoryResolver { get; }

        public MatchSettings Settings =>
            Match.Settings;

        public CardZoneManager ZoneManager =>
            Match.ZoneManager;

        public PlayerState PlayerOne =>
            Match.PlayerOne;

        public PlayerState PlayerTwo =>
            Match.PlayerTwo;

        public MatchMode Mode =>
            Match.Mode;

        public MatchStatus Status =>
            Match.Status;

        public MatchPhase CurrentPhase =>
            Match.CurrentPhase;

        public int TurnNumber =>
            Match.TurnNumber;

        public int RoundNumber =>
            Match.RoundNumber;

        public PlayerState ActivePlayer =>
            Match.ActivePlayer;

        public PlayerState OpeningPlayer =>
            Match.OpeningPlayer;

        public PlayerState Winner =>
            Match.Winner;

        public VictoryReason VictoryReason =>
            Match.VictoryReason;

        public bool IsActive =>
            Match.IsActive;

        public bool IsTerminal =>
            Match.IsTerminal;

        public bool IsResolving =>
            Match.IsResolving;

        public MatchController(
            MatchSettings settings,
            PlayerState playerOne,
            PlayerState playerTwo)
        {
            Match = new MatchState(
                settings,
                playerOne,
                playerTwo);

            TurnManager =
                new TurnManager(Match);

            PhaseManager =
                new PhaseManager(
                    Match,
                    TurnManager);

            VictoryResolver =
                new VictoryResolver(Match);
        }
    }
}