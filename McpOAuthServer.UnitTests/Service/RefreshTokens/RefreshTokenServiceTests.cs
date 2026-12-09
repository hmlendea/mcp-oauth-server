using System;
using System.Collections.Generic;
using System.Globalization;

using Moq;

using NuciDAL.DataObjects;
using NuciDAL.Repositories;

using NuciLog.Core;

using NUnit.Framework;

using McpOAuthServer.DataAccess.DataObjects;
using McpOAuthServer.Service.Models;
using McpOAuthServer.Service.RefreshTokens;

namespace McpOAuthServer.UnitTests.Service.RefreshTokens
{
    [TestFixture]
    public sealed class RefreshTokenServiceTests
    {
        private Mock<IFileRepository<RefreshTokenDataObject>> repository = null!;
        private Mock<ILogger> logger = null!;
        private RefreshTokenService service = null!;

        [SetUp]
        public void SetUp()
        {
            repository = new();
            logger = new();
            service = new(repository.Object, logger.Object);
        }

        [Test]
        public void GivenARefreshToken_WhenCreating_ThenItIsPersistedAndReturned()
        {
            RefreshToken token = BuildToken();
            string result = service.Create(token);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result, Is.Not.Empty);
                Assert.That(token.Id, Is.EqualTo(result));
            }

            repository.Verify(repository => repository.Add(It.Is<RefreshTokenDataObject>(stored =>
                stored.Id == result && stored.ClientId == "client-613" && stored.UserId == "user-613")), Times.Once);
            repository.Verify(repository => repository.SaveChanges(), Times.Once);
        }

        [Test]
        public void GivenAStoredToken_WhenConsuming_ThenItIsRemovedAndMapped()
        {
            repository.Setup(repository => repository.Get("refresh-42")).Returns(BuildDataObject());

            RefreshToken result = service.Consume("refresh-42");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.ClientId, Is.EqualTo("client-613"));
                Assert.That(result.Scope, Is.EqualTo("memories"));
                Assert.That(result.ExpiryDateTime, Is.EqualTo(DateTimeOffset.Parse("2026-01-01T10:30:00+00:00", CultureInfo.InvariantCulture)));
            }

            repository.Verify(repository => repository.Remove("refresh-42"), Times.Once);
            repository.Verify(repository => repository.SaveChanges(), Times.Once);
        }

        [Test]
        public void GivenAnUnknownToken_WhenConsuming_ThenKeyNotFoundIsThrown()
        {
            repository.Setup(repository => repository.Get("missing-token"))
                .Throws(new EntityNotFoundException("missing-token", "RefreshToken"));

            Assert.That(() => service.Consume("missing-token"), Throws.TypeOf<KeyNotFoundException>());
            repository.Verify(repository => repository.SaveChanges(), Times.Never);
        }

        [Test]
        public void GivenAnExistingToken_WhenRevoking_ThenItIsRemoved()
        {
            repository.Setup(repository => repository.TryGet("refresh-42")).Returns(BuildDataObject());

            Assert.That(service.Revoke("refresh-42"), Is.True);

            repository.Verify(repository => repository.Remove("refresh-42"), Times.Once);
            repository.Verify(repository => repository.SaveChanges(), Times.Once);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("missing-token")]
        public void GivenAnAbsentToken_WhenRevoking_ThenFalseIsReturned(string token)
        {
            repository.Setup(repository => repository.TryGet(It.IsAny<string>()))
                .Returns((RefreshTokenDataObject)null!);

            Assert.That(service.Revoke(token), Is.False);
            repository.Verify(repository => repository.Remove(It.IsAny<string>()), Times.Never);
        }

        private static RefreshToken BuildToken()
            => new()
            {
                ClientId = "client-613",
                UserId = "user-613",
                Scope = "memories",
                Audience = "https://memory.example.com/mcp",
                Nonce = "nonce-42",
                ExpiryDateTime = DateTimeOffset.Parse("2026-01-01T10:30:00+00:00", CultureInfo.InvariantCulture)
            };

        private static RefreshTokenDataObject BuildDataObject()
            => new()
            {
                Id = "refresh-42",
                ClientId = "client-613",
                UserId = "user-613",
                Scope = "memories",
                Audience = "https://memory.example.com/mcp",
                Nonce = "nonce-42",
                ExpiryTimestamp = "2026-01-01T10:30:00+00:00"
            };
    }
}
