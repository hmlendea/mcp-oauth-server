using NUnit.Framework;

using McpOAuthServer.Service.Security;

namespace McpOAuthServer.UnitTests.Service.Security
{
    [TestFixture]
    public sealed class SecureTokenGeneratorTests
    {
        [Test]
        public void GivenANewToken_WhenGeneratingTwo_ThenTheyDifferAndAreUrlSafe()
        {
            string first = SecureTokenGenerator.GenerateToken();
            string second = SecureTokenGenerator.GenerateToken();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.Not.Empty);
                Assert.That(second, Is.Not.EqualTo(first));
                Assert.That(first, Does.Not.Contain("+"));
                Assert.That(first, Does.Not.Contain("/"));
                Assert.That(first, Does.Not.Contain("="));
            }
        }

        [Test]
        public void GivenANewClientId_WhenGenerating_ThenItIsShorterThanTheToken()
        {
            string clientId = SecureTokenGenerator.GenerateClientId();
            string token = SecureTokenGenerator.GenerateToken();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(clientId, Is.Not.Empty);
                Assert.That(clientId.Length, Is.LessThan(token.Length));
                Assert.That(clientId, Does.Not.Contain("="));
            }
        }
    }
}
