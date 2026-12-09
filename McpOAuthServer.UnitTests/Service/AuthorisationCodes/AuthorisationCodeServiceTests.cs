using System;
using System.Collections.Generic;
using System.Globalization;

using Moq;

using NuciDAL.DataObjects;
using NuciDAL.Repositories;

using NuciLog.Core;

using NUnit.Framework;

using McpOAuthServer.DataAccess.DataObjects;
using McpOAuthServer.Service.AuthorisationCodes;
using McpOAuthServer.Service.Models;

namespace McpOAuthServer.UnitTests.Service.AuthorisationCodes
{
    [TestFixture]
    public sealed class AuthorisationCodeServiceTests
    {
        private Mock<IFileRepository<AuthorisationCodeDataObject>> repository = null!;
        private Mock<ILogger> logger = null!;
        private AuthorisationCodeService service = null!;

        [SetUp]
        public void SetUp()
        {
            repository = new();
            logger = new();
            service = new(repository.Object, logger.Object);
        }

        [Test]
        public void GivenAnAuthorisationCode_WhenCreating_ThenItIsPersistedAndReturned()
        {
            AuthorisationCode code = BuildCode();
            string result = service.Create(code);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result, Is.Not.Empty);
                Assert.That(code.Id, Is.EqualTo(result));
            }

            repository.Verify(repository => repository.Add(It.Is<AuthorisationCodeDataObject>(stored =>
                stored.Id == result && stored.ClientId == "client-613" && stored.UserId == "user-613")), Times.Once);
            repository.Verify(repository => repository.SaveChanges(), Times.Once);
        }

        [Test]
        public void GivenAStoredCode_WhenConsuming_ThenItIsRemovedAndMapped()
        {
            repository.Setup(repository => repository.Get("code-42")).Returns(BuildDataObject());

            AuthorisationCode result = service.Consume("code-42");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.ClientId, Is.EqualTo("client-613"));
                Assert.That(result.Scope, Is.EqualTo("memories"));
                Assert.That(result.ExpiryDateTime, Is.EqualTo(DateTimeOffset.Parse("2026-01-01T10:30:00+00:00", CultureInfo.InvariantCulture)));
            }

            repository.Verify(repository => repository.Remove("code-42"), Times.Once);
            repository.Verify(repository => repository.SaveChanges(), Times.Once);
        }

        [Test]
        public void GivenAnUnknownCode_WhenConsuming_ThenKeyNotFoundIsThrown()
        {
            repository.Setup(repository => repository.Get("missing-code"))
                .Throws(new EntityNotFoundException("missing-code", "AuthorisationCode"));

            Assert.That(() => service.Consume("missing-code"), Throws.TypeOf<KeyNotFoundException>());
            repository.Verify(repository => repository.SaveChanges(), Times.Never);
        }

        [TestCase("")]
        [TestCase("   ")]
        public void GivenABlankCode_WhenConsuming_ThenArgumentExceptionIsThrown(string code)
            => Assert.That(() => service.Consume(code), Throws.TypeOf<ArgumentException>());

        private static AuthorisationCode BuildCode()
            => new()
            {
                ClientId = "client-613",
                UserId = "user-613",
                RedirectUri = "https://chatgpt.com/connector_platform_oauth_redirect",
                Scope = "memories",
                Audience = "https://memory.example.com/mcp",
                CodeChallenge = "challenge-42",
                Nonce = "nonce-42",
                AuthenticationDateTime = DateTimeOffset.Parse("2026-01-01T10:29:00+00:00", CultureInfo.InvariantCulture),
                ExpiryDateTime = DateTimeOffset.Parse("2026-01-01T10:30:00+00:00", CultureInfo.InvariantCulture)
            };

        private static AuthorisationCodeDataObject BuildDataObject()
            => new()
            {
                Id = "code-42",
                ClientId = "client-613",
                UserId = "user-613",
                RedirectUri = "https://chatgpt.com/connector_platform_oauth_redirect",
                Scope = "memories",
                Audience = "https://memory.example.com/mcp",
                CodeChallenge = "challenge-42",
                Nonce = "nonce-42",
                AuthenticationTimestamp = "2026-01-01T10:29:00+00:00",
                ExpiryTimestamp = "2026-01-01T10:30:00+00:00"
            };
    }
}
