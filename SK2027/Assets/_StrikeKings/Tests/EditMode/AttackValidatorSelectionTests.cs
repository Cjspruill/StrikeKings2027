using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackValidatorSelectionTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;

    private AttackCardData attackDefinition;
    private EnergyCardData energyDefinition;
    private SpecialCardData specialDefinition;
    private NowOrNeverCardData nowOrNeverDefinition;

    private CardZoneManager zones;
    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private AttackValidator validator;

    [SetUp]
    public void SetUp()
    {
        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        specialDefinition =
            ScriptableObject.CreateInstance<SpecialCardData>();

        nowOrNeverDefinition =
            ScriptableObject.CreateInstance<NowOrNeverCardData>();

        var serialized = new SerializedObject(attackDefinition);

        serialized.FindProperty("eligibleTiers").intValue =
            (int)AttackTier.Tier1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        zones = new CardZoneManager();

        playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);

        var turnManager = new TurnManager(match);

        var phaseManager = new PhaseManager(
            match,
            turnManager);

        validator = new AttackValidator(phaseManager);

        Assert.That(match.TryBeginInitialization(), Is.True);

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.That(match.TryActivate(4), Is.True);

        Assert.That(
            turnManager.TryInitializeCurrentTurn(),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(database);

        UnityEngine.Object.DestroyImmediate(attackDefinition);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
        UnityEngine.Object.DestroyImmediate(specialDefinition);
        UnityEngine.Object.DestroyImmediate(nowOrNeverDefinition);
    }

    private void Register(
        int instanceId,
        int ownerId = 4,
        CardZone zone = CardZone.Hand,
        CardData definition = null)
    {
        zones.RegisterCard(
            new CardInstance(
                instanceId,
                ownerId,
                definition ?? attackDefinition),
            zone);
    }

    private static AttackSequenceSelection CreateSequence(
        params int[] instanceIds)
    {
        var selections =
            new AttackSelection[instanceIds.Length];

        for (int i = 0; i < instanceIds.Length; i++)
        {
            selections[i] = new AttackSelection(
                instanceIds[i],
                AttackTier.Tier1);
        }

        return new AttackSequenceSelection(selections);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void Validate_OwnedAttackCardsInHand_AreValid(
        int cardCount)
    {
        var instanceIds = new int[cardCount];

        for (int i = 0; i < cardCount; i++)
        {
            int id = i + 1;

            Register(id);

            instanceIds[i] = id;
        }

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(instanceIds));

        Assert.That(result.IsValid, Is.True);
        Assert.That(result.RejectedSelectionIndex, Is.Null);
        Assert.That(result.RejectedCardInstanceId, Is.Null);
    }

    [Test]
    public void Validate_NullSequence_IsRejected()
    {
        var result = validator.ValidateCardSelections(
            4,
            9,
            null);

        Assert.That(result.IsValid, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.MissingSequence));

        Assert.That(result.RejectedSelectionIndex, Is.Null);
        Assert.That(result.RejectedCardInstanceId, Is.Null);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Validate_UnregisteredCard_IdentifiesRejectedSelection(
        int missingIndex)
    {
        for (int i = 0; i < 3; i++)
        {
            if (i != missingIndex)
                Register(i + 1);
        }

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(1, 2, 3));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownCard));

        Assert.That(
            result.RejectedSelectionIndex,
            Is.EqualTo(missingIndex));

        Assert.That(
            result.RejectedCardInstanceId,
            Is.EqualTo(missingIndex + 1));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Validate_OpponentCard_IdentifiesOwnershipViolation(
        int opponentCardIndex)
    {
        for (int i = 0; i < 3; i++)
        {
            Register(
                i + 1,
                ownerId: i == opponentCardIndex ? 9 : 4);
        }

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(1, 2, 3));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.WrongCardOwner));

        Assert.That(
            result.RejectedSelectionIndex,
            Is.EqualTo(opponentCardIndex));

        Assert.That(
            result.RejectedCardInstanceId,
            Is.EqualTo(opponentCardIndex + 1));
    }

    [TestCase(CardType.Energy)]
    [TestCase(CardType.Special)]
    [TestCase(CardType.NowOrNever)]
    public void Validate_NonAttackCard_IsRejected(CardType cardType)
    {
        CardData definition;

        switch (cardType)
        {
            case CardType.Energy:
                definition = energyDefinition;
                break;

            case CardType.Special:
                definition = specialDefinition;
                break;

            default:
                definition = nowOrNeverDefinition;
                break;
        }

        Register(1, definition: definition);

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(1));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.InvalidCardType));

        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(0));
        Assert.That(result.RejectedCardInstanceId, Is.EqualTo(1));
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    public void Validate_AttackOutsideHand_IsRejected(CardZone zone)
    {
        Register(1, zone: zone);

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(1));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotInHand));
    }

    [Test]
    public void Validate_UsesCurrentCardLocation()
    {
        Register(1);

        var sequence = CreateSequence(1);

        Assert.That(
            validator.ValidateCardSelections(
                4,
                9,
                sequence).IsValid,
            Is.True);

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.Hand,
                CardZone.DiscardPile),
            Is.True);

        var result = validator.ValidateCardSelections(
            4,
            9,
            sequence);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.CardNotInHand));
    }

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void Validate_UnresolvedCard_ContextRejectionTakesPriority(
        CardZone zone)
    {
        Register(1, zone: zone);

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(1));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnresolvedAttackCards));

        Assert.That(result.RejectedSelectionIndex, Is.Null);
    }

    [Test]
    public void Validate_InvalidContext_TakesPriorityOverMissingSequence()
    {
        var result = validator.ValidateCardSelections(
            9,
            4,
            null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.AttackerNotActivePlayer));
    }

    [Test]
    public void Validate_DoesNotMutateCardLocations()
    {
        Register(1);
        Register(2);
        Register(3);

        var sequence = CreateSequence(3, 1, 2);

        int transactionCount = 0;

        zones.OnTransactionCommitted += _ =>
            transactionCount++;

        for (int i = 0; i < 10; i++)
        {
            Assert.That(
                validator.ValidateCardSelections(
                    4,
                    9,
                    sequence).IsValid,
                Is.True);
        }

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
        Assert.That(zones.GetZone(3), Is.EqualTo(CardZone.Hand));

        Assert.That(zones.RegisteredCardCount, Is.EqualTo(3));
        Assert.That(transactionCount, Is.Zero);
    }

    [Test]
    public void Validate_FirstInvalidSelection_FollowsSequenceOrder()
    {
        Register(3);

        Register(2, ownerId: 9);

        var result = validator.ValidateCardSelections(
            4,
            9,
            CreateSequence(3, 2, 1));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.WrongCardOwner));

        Assert.That(result.RejectedSelectionIndex, Is.EqualTo(1));
        Assert.That(result.RejectedCardInstanceId, Is.EqualTo(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Validate_TierEligibility_IsDeferredToNextValidationStage(
        bool requestsSubstitution)
    {
        Register(1);

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    1,
                    AttackTier.Tier3,
                    requestsSubstitution)
            });

        var result = validator.ValidateCardSelections(
            4,
            9,
            sequence);

        Assert.That(result.IsValid, Is.True);
    }
}