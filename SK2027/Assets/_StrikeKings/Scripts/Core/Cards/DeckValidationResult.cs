using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class DeckValidationResult
    {
        public IReadOnlyList<DeckValidationError>
            Errors
        { get; }

        public int TotalCardCount { get; }

        public int ErrorCount =>
            Errors.Count;

        public bool IsValid =>
            ErrorCount == 0;

        internal DeckValidationResult(
            int totalCardCount,
            IReadOnlyList<DeckValidationError> errors)
        {
            if (totalCardCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(totalCardCount));
            }

            if (errors == null)
            {
                throw new ArgumentNullException(
                    nameof(errors));
            }

            var snapshot =
                new List<DeckValidationError>(
                    errors.Count);

            foreach (var error in errors)
            {
                if (error == null)
                {
                    throw new ArgumentException(
                        "Validation errors cannot contain null.",
                        nameof(errors));
                }

                snapshot.Add(error);
            }

            TotalCardCount = totalCardCount;
            Errors = snapshot.AsReadOnly();
        }

        public bool HasError(
            DeckValidationErrorType errorType)
        {
            foreach (var error in Errors)
            {
                if (error.ErrorType == errorType)
                    return true;
            }

            return false;
        }
    }
}