using System;

namespace StrikeKings.Core
{
    public sealed class DeckValidationError
    {
        public DeckValidationErrorType ErrorType { get; }

        public string Message { get; }

        public string CardId { get; }

        public int? ExpectedCount { get; }

        public int? ActualCount { get; }

        internal DeckValidationError(
            DeckValidationErrorType errorType,
            string message,
            string cardId = null,
            int? expectedCount = null,
            int? actualCount = null)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                throw new ArgumentException(
                    "An error message is required.",
                    nameof(message));
            }

            ErrorType = errorType;
            Message = message;
            CardId = cardId;
            ExpectedCount = expectedCount;
            ActualCount = actualCount;
        }
    }
}