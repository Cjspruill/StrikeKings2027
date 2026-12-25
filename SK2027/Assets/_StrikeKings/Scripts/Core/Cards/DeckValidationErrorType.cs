namespace StrikeKings.Core
{
    public enum DeckValidationErrorType
    {
        EmptyDeck = 0,
        InvalidDeckSize = 1,
        NullCardDefinition = 2,
        InvalidCardId = 3,
        DuplicateCardDefinition = 4,
        InvalidCardQuantity = 5,
        MissingRequiredCard = 6,
        UnexpectedCard = 7,
        InvalidCardType = 8,

        CardNotInActiveCatalog = 9,
        NonAuthoritativeDefinition = 10
    }
}