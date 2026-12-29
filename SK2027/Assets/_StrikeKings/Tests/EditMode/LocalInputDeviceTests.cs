using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class LocalInputDeviceTests
{
    [Test]
    public void LogicalDeviceIdentityIncludesKindAndPairing()
    {
        var keyboard = LocalInputDevice.KeyboardMouse;
        var zero = LocalInputDevice.Gamepad(0);
        Assert.That(keyboard.IsValid, Is.True);
        Assert.That(zero.IsValid, Is.True);
        Assert.That(keyboard, Is.Not.EqualTo(zero));
        Assert.That(LocalInputDevice.Gamepad(4), Is.EqualTo(LocalInputDevice.Gamepad(4)));
        Assert.That(LocalInputDevice.Gamepad(4), Is.Not.EqualTo(LocalInputDevice.Gamepad(5)));
        Assert.That(LocalInputDevice.Gamepad(4).GetHashCode(),
            Is.EqualTo(LocalInputDevice.Gamepad(4).GetHashCode()));
        Assert.That(default(LocalInputDevice).IsValid, Is.False);
        Assert.Throws<ArgumentOutOfRangeException>(() => LocalInputDevice.Gamepad(-1));
    }

    [Test]
    public void SharedRequiresOneKeyboardMouseSource()
    {
        var k = LocalInputDevice.KeyboardMouse;
        var g = LocalInputDevice.Gamepad(1);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.SharedKeyboardMouse, k, k), Is.True);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.SharedKeyboardMouse, k, g), Is.False);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.SharedKeyboardMouse, g, g), Is.False);
    }

    [Test]
    public void SeparateRequiresDistinctPairedGamepads()
    {
        var g = LocalInputDevice.Gamepad(1);
        var h = LocalInputDevice.Gamepad(2);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.TwoGamepads, g, h), Is.True);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.TwoGamepads, g, g), Is.False);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.TwoGamepads, g,
            LocalInputDevice.KeyboardMouse), Is.False);
    }

    [Test]
    public void MixedSupportsEitherParticipantAssignment()
    {
        var k = LocalInputDevice.KeyboardMouse;
        var g = LocalInputDevice.Gamepad(11);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.MixedKeyboardMouseAndGamepad, k, g), Is.True);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.MixedKeyboardMouseAndGamepad, g, k), Is.True);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.MixedKeyboardMouseAndGamepad, k, k), Is.False);
        Assert.That(LocalInputRouter.IsValidAssignment(MatchInputScheme.MixedKeyboardMouseAndGamepad, g,
            LocalInputDevice.Gamepad(12)), Is.False);
    }

    [TestCase(MatchInputScheme.None)]
    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    [TestCase((MatchInputScheme)99)]
    public void NonLocalSchemesRejected(MatchInputScheme scheme)
    {
        Assert.That(LocalInputRouter.IsValidAssignment(scheme,
            LocalInputDevice.KeyboardMouse, LocalInputDevice.Gamepad(1)), Is.False);
    }

    [Test]
    public void DefaultDeviceRejectedForEveryLocalScheme()
    {
        foreach (var scheme in new[] { MatchInputScheme.SharedKeyboardMouse,
            MatchInputScheme.TwoGamepads, MatchInputScheme.MixedKeyboardMouseAndGamepad })
            Assert.That(LocalInputRouter.IsValidAssignment(scheme, default,
                LocalInputDevice.KeyboardMouse), Is.False);
    }
}
