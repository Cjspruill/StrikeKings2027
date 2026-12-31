using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    public enum ReleaseFrontEndScreen { Home, Setup, Match, Results }

    // A historical state token. All navigation mutations require the exact
    // current instance, so delayed selection callbacks cannot launch or leave
    // a different screen or match.
    public sealed class ReleaseFrontEndState
    {
        public ReleaseFrontEndScreen Screen { get; }
        public ReleaseMatchSetup Setup { get; }
        public Guid? MatchId { get; }
        public ReleaseSceneMatchResult Result { get; }

        internal ReleaseFrontEndState(ReleaseFrontEndScreen screen, ReleaseMatchSetup setup,
            Guid? matchId = null, ReleaseSceneMatchResult result = null)
        {
            Screen = screen;
            Setup = setup;
            MatchId = matchId;
            Result = result;
        }
    }

    // Front-end navigation and launch authority. It does not select gameplay
    // actions, advance time, load Unity scenes or own a second match.
    // The front-end presenter is responsible for confirmation of leave actions.
    public sealed class ReleaseFrontEndFlow
    {
        private readonly ReleaseMatchContent content;
        private readonly ReleaseMatchSceneHost host;
        private ReleaseFrontEndState state;
        public IReadOnlyList<ReleaseFighterMenuEntry> Fighters { get; }
        public string LastError { get; private set; }

        public ReleaseFrontEndFlow(ReleaseMatchContent content, ReleaseMatchSceneHost host)
        {
            this.content = content != null ? content : throw new ArgumentNullException(nameof(content));
            this.host = host != null ? host : throw new ArgumentNullException(nameof(host));
            if (host.HasSession)
                throw new InvalidOperationException("Front-end requires an idle scene host.");
            var roster = content.Fighters;
            if (roster == null || roster.Count != 8 || roster.Any(f => f == null))
                throw new ArgumentException("Eight release fighter references are required.", nameof(content));
            Fighters = Array.AsReadOnly(roster.Select(f => new ReleaseFighterMenuEntry(f)).ToArray());
            string first = Fighters.Any(f => f.FighterId == "fighter_abraxas") ?
                "fighter_abraxas" : Fighters[0].FighterId;
            string second = Fighters.Any(f => f.FighterId == "fighter_bones") ?
                "fighter_bones" : Fighters[1].FighterId;
            var setup = new ReleaseMatchSetup(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse,
                AIDifficulty.Medium, 123, first, second);
            ValidateSetup(setup);
            state = new ReleaseFrontEndState(ReleaseFrontEndScreen.Home, setup);
        }

        // Terminal results are observed, not synthesized. A stopped match can
        // still yield its retained authoritative result without a live session.
        public ReleaseFrontEndState Current
        {
            get
            {
                if (state.Screen == ReleaseFrontEndScreen.Match && host != null &&
                    state.MatchId.HasValue && host.LastResult != null &&
                    host.LastResult.MatchId == state.MatchId.Value &&
                    (!host.HasSession || host.MatchId == state.MatchId))
                    state = new ReleaseFrontEndState(ReleaseFrontEndScreen.Results,
                        state.Setup, state.MatchId, host.LastResult);
                return state;
            }
        }

        public bool TryOpenSetup(ReleaseFrontEndState expected)
        {
            if (!Require(expected, ReleaseFrontEndScreen.Home)) return false;
            if (host.HasSession) return Fail("The scene host already owns a session.");
            return Publish(ReleaseFrontEndScreen.Setup, state.Setup);
        }

        public bool TryConfigure(ReleaseFrontEndState expected, ReleaseMatchSetup candidate)
        {
            if (!Require(expected, ReleaseFrontEndScreen.Setup)) return false;
            if (host.HasSession) return Fail("The scene host already owns a session.");
            try { ValidateSetup(candidate); }
            catch (Exception error) { return Fail(error.Message); }
            return Publish(ReleaseFrontEndScreen.Setup, candidate);
        }

        public bool TryBackHome(ReleaseFrontEndState expected)
        {
            if (!Require(expected, ReleaseFrontEndScreen.Setup)) return false;
            if (host.HasSession) return Fail("The scene host already owns a session.");
            return Publish(ReleaseFrontEndScreen.Home, state.Setup);
        }

        public bool TryLaunch(ReleaseFrontEndState expected)
        {
            if (!Require(expected, ReleaseFrontEndScreen.Setup)) return false;
            if (host.HasSession) return Fail("The scene host already owns a session.");
            try { ValidateSetup(state.Setup); }
            catch (Exception error) { return Fail(error.Message); }
            if (!host.TryStartFromFrontEnd(content, state.Setup.ToLaunchOptions(), state.Setup.CaptureAnalytics))
                return Fail(host.LastError ?? "Match startup failed.");
            return Publish(ReleaseFrontEndScreen.Match, state.Setup, host.MatchId);
        }

        public bool TryRematch(ReleaseFrontEndState expected)
        {
            if (!Require(expected, ReleaseFrontEndScreen.Results)) return false;
            if (!OwnsCurrentMatch() || !ReferenceEquals(state.Result, host.LastResult))
                return Fail("The result no longer belongs to this front-end match.");
            if (!host.TryReplayLastMatch(state.Result))
                return Fail(host.LastError ?? "Rematch is not currently available.");
            return Publish(ReleaseFrontEndScreen.Match, state.Setup, host.MatchId);
        }

        // Explicit leave request. The presenter must confirm an active-match
        // departure before calling this. Failed teardown retains navigation.
        public bool TryLeaveMatch(ReleaseFrontEndState expected)
        {
            if (host == null) return Fail("The scene host is unavailable.");
            var current = Current;
            if (expected == null || !ReferenceEquals(expected, current) ||
                (current.Screen != ReleaseFrontEndScreen.Match && current.Screen != ReleaseFrontEndScreen.Results))
                return Fail("The requested screen is stale or cannot leave a match.");
            if (!OwnsCurrentMatch()) return Fail("The scene host owns a different match.");
            if (host.HasSession && !host.TryStopMatch())
                return Fail(host.LastError ?? "Match teardown is pending.");
            return Publish(ReleaseFrontEndScreen.Setup, state.Setup);
        }

        private bool OwnsCurrentMatch()
        {
            if (!state.MatchId.HasValue || host == null) return false;
            if (host.HasSession) return host.MatchId == state.MatchId;
            return host.LastResult != null && host.LastResult.MatchId == state.MatchId.Value;
        }

        private bool Require(ReleaseFrontEndState expected, ReleaseFrontEndScreen screen)
        {
            if (host == null) return Fail("The scene host is unavailable.");
            if (expected == null || !ReferenceEquals(expected, Current) || state.Screen != screen)
                return Fail("The requested screen is stale or unavailable.");
            return true;
        }

        private void ValidateSetup(ReleaseMatchSetup candidate)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            if (candidate.HumanSeat != 0 && candidate.HumanSeat != 1)
                throw new ArgumentException("Human seat must be Player 1 or Player 2.");
            if (candidate.Mode == MatchMode.LocalPlayerVsPlayer && candidate.HumanSeat != 0)
                throw new ArgumentException("Local multiplayer has no single human seat.");
            if (candidate.KeyboardOnSecondSeat && candidate.InputScheme != MatchInputScheme.MixedKeyboardMouseAndGamepad)
                throw new ArgumentException("Keyboard seat selection applies only to mixed local input.");
            // The actual release catalog and MatchSettings are the sole rule
            // authority for valid fighter IDs, modes, difficulty and schemes.
            content.CreateSettings(candidate.Mode, candidate.InputScheme, candidate.Difficulty,
                candidate.Seed, candidate.PlayerOneFighterId, candidate.PlayerTwoFighterId);
        }

        private bool Publish(ReleaseFrontEndScreen screen, ReleaseMatchSetup setup, Guid? matchId = null)
        {
            state = new ReleaseFrontEndState(screen, setup, matchId);
            LastError = null;
            return true;
        }

        private bool Fail(string message) { LastError = message; return false; }
    }
}
