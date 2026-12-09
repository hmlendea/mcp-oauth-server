using System.Collections.Generic;

using NUnit.Framework;

using McpOAuthServer.Api;
using McpOAuthServer.Api.Models;

namespace McpOAuthServer.UnitTests.Api
{
    [TestFixture]
    public sealed class AuthorisationPageRendererTests
    {
        [Test]
        public void GivenOptionalValuesAreAbsent_WhenRenderingForm_ThenTheyAreOmitted()
        {
            string html = AuthorisationPageRenderer.RenderForm(new()
            {
                ClientName = "ChatGPT",
                Scopes = ["memories"],
                ResponseType = "code",
                ClientId = "client-613",
                RedirectUri = "https://chatgpt.com/callback",
                Scope = "memories",
                CodeChallenge = "challenge-42",
                CodeChallengeMethod = "S256"
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(html, Does.Contain("name=\"client_id\""));
                Assert.That(html, Does.Contain("name=\"code_challenge\""));
                Assert.That(html, Does.Not.Contain("name=\"state\""));
                Assert.That(html, Does.Not.Contain("name=\"resource\""));
                Assert.That(html, Does.Not.Contain("name=\"nonce\""));
            }
        }

        [Test]
        public void GivenHtmlInput_WhenRenderingForm_ThenItIsEncoded()
        {
            string html = AuthorisationPageRenderer.RenderForm(new()
            {
                ClientName = "Testy <script>",
                Scopes = ["scope&read"],
                ErrorMessage = "Invalid <input>"
            });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(html, Does.Contain("Testy &lt;script&gt;"));
                Assert.That(html, Does.Contain("scope&amp;read"));
                Assert.That(html, Does.Contain("Invalid &lt;input&gt;"));
                Assert.That(html, Does.Not.Contain("<script>"));
            }
        }

        [Test]
        public void GivenStateAndIssuer_WhenBuildingCodeRedirect_ThenQueryValuesAreEncoded()
        {
            string redirect = AuthorisationPageRenderer.BuildCodeRedirect(new()
            {
                RedirectUri = "https://chatgpt.com/callback?existing=1",
                State = "state value",
                Issuer = "https://auth.example.com",
                Parameters = [new KeyValuePair<string, string>("code", "code/value")]
            });

            Assert.That(
                redirect,
                Is.EqualTo("https://chatgpt.com/callback?existing=1&code=code%2Fvalue&state=state%20value&iss=https%3A%2F%2Fauth.example.com"));
        }

        [Test]
        public void GivenAnErrorRedirect_WhenBuildingIt_ThenErrorParametersAreIncluded()
        {
            string redirect = AuthorisationPageRenderer.BuildErrorRedirect(new()
            {
                RedirectUri = "https://chatgpt.com/callback",
                Parameters =
                [
                    new("error", "access_denied"),
                    new("error_description", "Denied")
                ],
                State = "state-42"
            });

            Assert.That(redirect, Does.Contain("error=access_denied&error_description=Denied&state=state-42"));
        }
    }
}
