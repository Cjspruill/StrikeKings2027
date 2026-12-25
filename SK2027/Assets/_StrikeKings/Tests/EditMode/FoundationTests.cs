using NUnit.Framework;

namespace StrikeKings.Tests.EditMode
{
    public class FoundationTests
    {
        [Test]
        public void TestEnvironment_IsOperational()
        {
            Assert.That(2 + 2, Is.EqualTo(4));
        }
    }
}