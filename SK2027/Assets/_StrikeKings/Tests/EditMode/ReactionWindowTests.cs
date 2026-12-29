using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class ReactionWindowTests
{
    private const int WindowId = 1;
    private const int PlayerId = 0;

    private static readonly ReactionChoice FirstChoice =
        new ReactionChoice(10);

    private static readonly ReactionChoice SecondChoice =
        new ReactionChoice(11);

    private static ReactionWindow CreateWindow(
        IEnumerable<ReactionChoice> choices = null)
    {
        return new ReactionWindow(
            WindowId,
            PlayerId,
            1,
            1,
            SpecialActivationTiming.OwnTurnOpenPhase,
            choices ?? new[]
            {
                FirstChoice,
                SecondChoice
            });
    }

    private static ReactionWindow CreateClaimedWindow()
    {
        var window = CreateWindow();

        Assert.IsTrue(
            window.TryConfirmReadiness(
                WindowId, PlayerId, 100d));

        Assert.IsTrue(
            window.TryClaim(
                WindowId, PlayerId, 101d));

        return window;
    }

    [Test]
    public void Constructor_PreservesIdentity()
    {
        var window = CreateWindow();

        Assert.AreEqual(WindowId, window.WindowId);
        Assert.AreEqual(PlayerId, window.AuthorizedPlayerId);

        Assert.AreEqual(1, window.TurnNumber);
        Assert.AreEqual(1, window.RoundNumber);

        Assert.AreEqual(
            SpecialActivationTiming.OwnTurnOpenPhase,
            window.Timing);

        Assert.AreEqual(
            ReactionWindowState.AwaitingReadiness,
            window.State);

        Assert.AreEqual(
            ReactionWindowCloseReason.None,
            window.CloseReason);

        Assert.AreEqual(3d, window.RemainingClaimSeconds);
        Assert.IsFalse(window.IsClosed);
    }

    [TestCase(0, 0, 1, 1)]
    [TestCase(1, -1, 1, 1)]
    [TestCase(1, 0, 0, 1)]
    [TestCase(1, 0, 1, 0)]
    public void InvalidIdentity_IsRejected(
        int windowId,
        int playerId,
        int turn,
        int round)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReactionWindow(
                windowId,
                playerId,
                turn,
                round,
                SpecialActivationTiming.OwnTurnOpenPhase,
                new[] { FirstChoice }));
    }

    [Test]
    public void EmptyChoices_AreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => CreateWindow(
                Array.Empty<ReactionChoice>()));
    }

    [Test]
    public void DefaultChoice_IsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => CreateWindow(
                new[] { default(ReactionChoice) }));
    }

    [Test]
    public void DuplicateChoices_AreRejected()
    {
        Assert.Throws<ArgumentException>(
            () => CreateWindow(
                new[] { FirstChoice, FirstChoice }));
    }

    [Test]
    public void Choices_AreCopiedFromSourceCollection()
    {
        var source = new List<ReactionChoice>
        {
            FirstChoice
        };

        var window = CreateWindow(source);

        source.Clear();
        source.Add(SecondChoice);

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        window.TryClaim(
            WindowId, PlayerId, 101d);

        Assert.AreEqual(1, window.EligibleChoices.Count);

        Assert.AreEqual(
            FirstChoice,
            window.EligibleChoices[0]);
    }

    [Test]
    public void FightOrFlight_ChoicesMayShareCardIdentity()
    {
        var window = CreateWindow(new[]
        {
            new ReactionChoice(
                10, FightOrFlightChoice.Fight),

            new ReactionChoice(
                10, FightOrFlightChoice.Flight)
        });

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        window.TryClaim(
            WindowId, PlayerId, 101d);

        Assert.AreEqual(2, window.EligibleChoices.Count);
    }

    [TestCase(
        SpecialActivationTiming.BeforeOwnAttackAttempt)]
    [TestCase(
        SpecialActivationTiming.IncomingAttackBeforeDamage)]
    [TestCase(
        SpecialActivationTiming.AfterIncomingAttackDamage)]
    public void LiveWindow_PreservesAttackIdentity(
        SpecialActivationTiming timing)
    {
        var window = new ReactionWindow(
            WindowId,
            PlayerId,
            2,
            1,
            timing,
            new[] { FirstChoice },
            sequenceId: 5,
            attemptIndex: 0);

        Assert.AreEqual(5, window.SequenceId);
        Assert.AreEqual(0, window.AttemptIndex);
    }

    [Test]
    public void LiveWindow_RequiresAttackIdentity()
    {
        Assert.Throws<ArgumentException>(
            () => new ReactionWindow(
                WindowId,
                PlayerId,
                1,
                1,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                new[] { FirstChoice }));
    }

    [Test]
    public void OpenWindow_RejectsAttackIdentity()
    {
        Assert.Throws<ArgumentException>(
            () => new ReactionWindow(
                WindowId,
                PlayerId,
                1,
                1,
                SpecialActivationTiming.OwnTurnOpenPhase,
                new[] { FirstChoice },
                sequenceId: 5,
                attemptIndex: 0));
    }

    [Test]
    public void InvalidTiming_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReactionWindow(
                WindowId,
                PlayerId,
                1,
                1,
                SpecialActivationTiming.None,
                new[] { FirstChoice }));
    }

    [Test]
    public void ConfiguredDuration_IsPreserved()
    {
        var window = new ReactionWindow(
            WindowId,
            PlayerId,
            1,
            1,
            SpecialActivationTiming.OwnTurnOpenPhase,
            new[] { FirstChoice },
            claimDurationSeconds: 5d);

        Assert.AreEqual(5d, window.ClaimDurationSeconds);
        Assert.AreEqual(5d, window.RemainingClaimSeconds);
    }

    [Test]
    public void BeforeReadiness_CannotClaimOrAdvance()
    {
        var window = CreateWindow();

        Assert.IsFalse(
            window.TryClaim(
                WindowId, PlayerId, 100d));

        Assert.IsFalse(
            window.TryAdvanceTo(WindowId, 100d));

        Assert.AreEqual(
            ReactionWindowState.AwaitingReadiness,
            window.State);

        Assert.AreEqual(3d, window.RemainingClaimSeconds);
    }

    [Test]
    public void Readiness_RequiresAuthorizedPlayer()
    {
        var window = CreateWindow();

        Assert.IsFalse(
            window.TryConfirmReadiness(
                WindowId, 1, 100d));

        Assert.IsTrue(
            window.TryConfirmReadiness(
                WindowId, PlayerId, 100d));

        Assert.AreEqual(
            ReactionWindowState.Available,
            window.State);
    }

    [Test]
    public void StaleWindowIdentity_IsRejected()
    {
        var window = CreateWindow();

        Assert.IsFalse(
            window.TryConfirmReadiness(
                WindowId + 1, PlayerId, 100d));

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        Assert.IsFalse(
            window.TryClaim(
                WindowId + 1, PlayerId, 101d));

        Assert.IsFalse(
            window.TryAdvanceTo(
                WindowId + 1, 103d));

        Assert.IsFalse(
            window.TryCancel(WindowId + 1));

        Assert.AreEqual(
            ReactionWindowState.Available,
            window.State);
    }

    [Test]
    public void Claim_RequiresAuthorizedPlayer()
    {
        var window = CreateWindow();

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        Assert.IsFalse(
            window.TryClaim(
                WindowId, 1, 101d));

        Assert.IsTrue(
            window.TryClaim(
                WindowId, PlayerId, 101d));

        Assert.IsTrue(window.IsClaimed);
    }

    [Test]
    public void Choices_RemainHiddenUntilClaimed()
    {
        var window = CreateWindow();

        Assert.AreEqual(0, window.EligibleChoices.Count);

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        Assert.AreEqual(0, window.EligibleChoices.Count);

        window.TryClaim(
            WindowId, PlayerId, 101d);

        Assert.AreEqual(2, window.EligibleChoices.Count);
    }

    [Test]
    public void DuplicateClaim_IsRejected()
    {
        var window = CreateClaimedWindow();

        Assert.IsFalse(
            window.TryClaim(
                WindowId, PlayerId, 101.5d));

        Assert.IsFalse(
            window.TryConfirmReadiness(
                WindowId, PlayerId, 102d));

        Assert.AreEqual(
            ReactionWindowState.Claimed,
            window.State);

        Assert.AreEqual(2d, window.RemainingClaimSeconds);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Deadline_ClosesWindowAsExpired(
        bool attemptClaim)
    {
        var window = CreateWindow();

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        if (attemptClaim)
        {
            Assert.IsFalse(
                window.TryClaim(
                    WindowId, PlayerId, 103d));
        }
        else
        {
            Assert.IsTrue(
                window.TryAdvanceTo(
                    WindowId, 103d));
        }

        Assert.IsTrue(window.IsClosed);

        Assert.AreEqual(
            ReactionWindowCloseReason.Expired,
            window.CloseReason);

        Assert.AreEqual(0, window.EligibleChoices.Count);
    }

    [Test]
    public void ClaimedWindow_SelectionIsUntimed()
    {
        var window = CreateClaimedWindow();

        Assert.IsFalse(
            window.TryAdvanceTo(
                WindowId, 500d));

        Assert.IsTrue(
            window.TryBeginResolution(
                WindowId, PlayerId, FirstChoice));

        Assert.AreEqual(
            ReactionWindowState.Resolving,
            window.State);
    }

    [Test]
    public void UnofferedChoice_IsRejected()
    {
        var window = CreateClaimedWindow();

        Assert.IsFalse(
            window.TryBeginResolution(
                WindowId,
                PlayerId,
                new ReactionChoice(999)));

        Assert.AreEqual(
            ReactionWindowState.Claimed,
            window.State);

        Assert.IsNull(window.SelectedChoice);
    }

    [Test]
    public void Selection_RequiresAuthorizedParticipant()
    {
        var window = CreateClaimedWindow();

        Assert.IsFalse(
            window.TryBeginResolution(
                WindowId,
                1,
                FirstChoice));

        Assert.IsTrue(
            window.TryBeginResolution(
                WindowId,
                PlayerId,
                FirstChoice));
    }

    [Test]
    public void SelectedChoice_CannotBeReplacedDuringResolution()
    {
        var window = CreateClaimedWindow();

        window.TryBeginResolution(
            WindowId, PlayerId, FirstChoice);

        Assert.IsFalse(
            window.TryBeginResolution(
                WindowId, PlayerId, SecondChoice));

        Assert.AreEqual(
            FirstChoice,
            window.SelectedChoice.Value);
    }

    [Test]
    public void UncommittedRejection_ReturnsToClaimedState()
    {
        var window = CreateClaimedWindow();

        window.TryBeginResolution(
            WindowId, PlayerId, FirstChoice);

        Assert.IsTrue(
            window.TryRejectUncommittedChoice(
                WindowId, FirstChoice));

        Assert.AreEqual(
            ReactionWindowState.Claimed,
            window.State);

        Assert.IsNull(window.SelectedChoice);

        Assert.AreEqual(2d, window.RemainingClaimSeconds);

        Assert.IsTrue(
            window.TryBeginResolution(
                WindowId, PlayerId, SecondChoice));
    }

    [Test]
    public void IncorrectResolutionIdentity_IsRejected()
    {
        var window = CreateClaimedWindow();

        window.TryBeginResolution(
            WindowId, PlayerId, FirstChoice);

        Assert.IsFalse(
            window.TryCompleteResolution(
                WindowId + 1, FirstChoice));

        Assert.IsFalse(
            window.TryCompleteResolution(
                WindowId, SecondChoice));

        Assert.IsFalse(
            window.TryRejectUncommittedChoice(
                WindowId, SecondChoice));

        Assert.AreEqual(
            ReactionWindowState.Resolving,
            window.State);
    }

    [Test]
    public void CompletedResolution_ClosesExactlyOnce()
    {
        var window = CreateClaimedWindow();

        window.TryBeginResolution(
            WindowId, PlayerId, FirstChoice);

        Assert.IsTrue(
            window.TryCompleteResolution(
                WindowId, FirstChoice));

        Assert.IsTrue(window.IsClosed);

        Assert.AreEqual(
            ReactionWindowCloseReason.Resolved,
            window.CloseReason);

        Assert.IsFalse(
            window.TryCompleteResolution(
                WindowId, FirstChoice));

        Assert.IsFalse(
            window.TryBeginResolution(
                WindowId, PlayerId, SecondChoice));

        Assert.AreEqual(0, window.EligibleChoices.Count);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Decline_ClosesAvailableOrClaimedWindow(
        bool claimed)
    {
        var window = CreateWindow();

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        if (claimed)
        {
            window.TryClaim(
                WindowId, PlayerId, 101d);
        }

        Assert.IsTrue(
            window.TryDecline(
                WindowId, PlayerId,
                claimed ? 500d : 101d));

        Assert.IsTrue(window.IsClosed);

        Assert.AreEqual(
            ReactionWindowCloseReason.Declined,
            window.CloseReason);
    }

    [Test]
    public void LateDecline_RecordsExpirationInstead()
    {
        var window = CreateWindow();

        window.TryConfirmReadiness(
            WindowId, PlayerId, 100d);

        Assert.IsFalse(
            window.TryDecline(
                WindowId, PlayerId, 103d));

        Assert.AreEqual(
            ReactionWindowCloseReason.Expired,
            window.CloseReason);
    }

    [Test]
    public void ResolvingWindow_CannotBeDeclinedOrCancelled()
    {
        var window = CreateClaimedWindow();

        window.TryBeginResolution(
            WindowId, PlayerId, FirstChoice);

        Assert.IsFalse(
            window.TryDecline(
                WindowId, PlayerId, 102d));

        Assert.IsFalse(
            window.TryCancel(WindowId));

        Assert.AreEqual(
            ReactionWindowState.Resolving,
            window.State);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Cancel_ClosesUnresolvedWindow(int stage)
    {
        var window = CreateWindow();

        if (stage >= 1)
        {
            window.TryConfirmReadiness(
                WindowId, PlayerId, 100d);
        }

        if (stage >= 2)
        {
            window.TryClaim(
                WindowId, PlayerId, 101d);
        }

        Assert.IsTrue(window.TryCancel(WindowId));
        Assert.IsFalse(window.TryCancel(WindowId));

        Assert.IsTrue(window.IsClosed);

        Assert.AreEqual(
            ReactionWindowCloseReason.Cancelled,
            window.CloseReason);
    }
}