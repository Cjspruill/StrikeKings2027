using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class CardZoneManagerAccessTests
{
    [TestCase("RegisterCard")]
    [TestCase("TryRegisterCards")]
    [TestCase("TryTransferCard")]
    [TestCase("TryTransferCards")]
    public void MutationMethod_IsRestrictedToCoreAssembly(
        string methodName)
    {
        var publicMethods = typeof(CardZoneManager)
            .GetMethods(
                BindingFlags.Public |
                BindingFlags.Instance |
                BindingFlags.DeclaredOnly);

        Assert.IsFalse(
            publicMethods.Any(
                method => method.Name == methodName),
            $"{methodName} must not expose public mutation.");

        var internalMethods = typeof(CardZoneManager)
            .GetMethods(
                BindingFlags.NonPublic |
                BindingFlags.Instance |
                BindingFlags.DeclaredOnly);

        Assert.IsTrue(
            internalMethods.Any(
                method =>
                    method.Name == methodName &&
                    method.IsAssembly),
            $"{methodName} must remain accessible within Core.");
    }
}