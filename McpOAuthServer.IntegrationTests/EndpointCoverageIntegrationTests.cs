using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc.Testing;

using NUnit.Framework;

namespace McpOAuthServer.IntegrationTests
{
    [TestFixture]
    public sealed class EndpointCoverageIntegrationTests
    {
        private static string RedirectUri => "https://chatgpt.com/connector_platform_oauth_redirect";

        private string temporaryDirectory = string.Empty;
        private IntegrationTestApplicationFactory? applicationFactory;
        private HttpClient? client;

        private HttpClient Client
        {
            get
            {
                if (client is null)
                {
                    throw new InvalidOperationException("The client field must be initialised by SetUp.");
                }

                return client;
            }
        }

        [SetUp]
        public void SetUp()
        {
            temporaryDirectory = Path.Combine(Path.GetTempPath(), $"mcp-oauth-server-{Guid.NewGuid():N}");
            applicationFactory = new(temporaryDirectory);
            client = applicationFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new("https://127.0.0.1"),
                AllowAutoRedirect = false
            });
        }

        [TearDown]
        public void TearDown()
        {
            client?.Dispose();
            applicationFactory?.Dispose();

            if (Directory.Exists(temporaryDirectory))
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }

        [Test]
        public async Task GivenACompletePublicRegistration_WhenRegistering_ThenTheClientMetadataIsReturned()
        {
            using HttpResponseMessage response = await RegisterAsync("memories openid");
            string body = await response.Content.ReadAsStringAsync();

            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                Assert.That(root.GetProperty("client_id").GetString(), Is.Not.Empty);
                Assert.That(root.GetProperty("client_secret").GetString(), Is.Empty);
                Assert.That(root.GetProperty("token_endpoint_auth_method").GetString(), Is.EqualTo("none"));
                Assert.That(root.GetProperty("scope").GetString(), Is.EqualTo("memories openid"));
            }
        }

        [Test]
        public async Task GivenAConfidentialRegistration_WhenRegistering_ThenAClientSecretIsReturned()
        {
            string payload = "{" +
                "\"client_name\":\"ChatGPT\",\"redirect_uris\":[\"" + RedirectUri + "\"]," +
                "\"grant_types\":[\"authorization_code\"],\"scope\":[\"memories\"]," +
                "\"token_endpoint_auth_method\":\"client_secret_post\"}";

            using StringContent content = new(payload, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Client.PostAsync("/register", content);
            string body = await response.Content.ReadAsStringAsync();

            using JsonDocument document = JsonDocument.Parse(body);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                Assert.That(document.RootElement.GetProperty("client_secret").GetString(), Is.Not.Empty);
                Assert.That(
                    document.RootElement.GetProperty("token_endpoint_auth_method").GetString(),
                    Is.EqualTo("client_secret_post"));
            }
        }

        [Test]
        public async Task GivenNoRedirectUris_WhenRegistering_ThenTheRequestIsRejected()
        {
            const string payload = "{\"client_name\":\"ChatGPT\",\"redirect_uris\":[],\"scope\":[\"memories\"]}";
            using StringContent content = new(payload, Encoding.UTF8, "application/json");

            using HttpResponseMessage response = await Client.PostAsync("/register", content);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain("invalid_redirect_uri"));
            }
        }

        [Test]
        public async Task GivenNoAuthorizationHeader_WhenReadingUserInfo_ThenBadRequestIsReturned()
        {
            using HttpResponseMessage response = await Client.GetAsync("/userinfo");

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        [TestCase("Basic credentials")]
        [TestCase("Bearer not-a-token")]
        public async Task GivenAnInvalidAuthorizationHeader_WhenReadingUserInfo_ThenTheRequestFails(
            string authorization)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, "/userinfo");
            request.Headers.TryAddWithoutValidation("Authorization", authorization);

            using HttpResponseMessage response = await Client.SendAsync(request);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        }

        [Test]
        public async Task GivenInvalidClientCredentials_WhenRevoking_ThenUnauthorizedIsReturned()
        {
            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["client_id"] = "unknown-client",
                ["client_secret"] = "wrong-secret",
                ["token"] = "not-a-token"
            });

            using HttpResponseMessage response = await Client.PostAsync("/revoke", content);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(body, Does.Contain("invalid_client"));
            }
        }

        [Test]
        public async Task GivenAnUnsupportedGrantType_WhenExchangingToken_ThenUnsupportedGrantTypeIsReturned()
        {
            const string grantType = "client_credentials";

            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["grant_type"] = grantType,
                ["client_id"] = "unknown-client"
            });

            using HttpResponseMessage response = await Client.PostAsync("/token", content);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain("unsupported_grant_type"));
            }
        }

        [Test]
        public async Task GivenAnEmptyGrantType_WhenExchangingToken_ThenModelValidationFails()
        {
            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["grant_type"] = string.Empty,
                ["client_id"] = "unknown-client"
            });

            using HttpResponseMessage response = await Client.PostAsync("/token", content);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }

        [Test]
        public async Task GivenAnUnknownAuthorizationCode_WhenExchangingToken_ThenInvalidGrantIsReturned()
        {
            string clientId = await OAuthTestClient.RegisterClientAsync(Client, RedirectUri, "memories");

            using HttpResponseMessage response = await OAuthTestClient.ExchangeCodeAsync(
                Client,
                clientId,
                RedirectUri,
                "not-a-real-code",
                OAuthTestClient.CreateCodeVerifier(),
                IntegrationTestApplicationFactory.ApiResource);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain("invalid_grant"));
            }
        }

        [Test]
        public async Task GivenAnUnknownRefreshToken_WhenRefreshing_ThenInvalidGrantIsReturned()
        {
            string clientId = await OAuthTestClient.RegisterClientAsync(Client, RedirectUri, "memories");

            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = clientId,
                ["refresh_token"] = "not-a-real-refresh-token"
            });

            using HttpResponseMessage response = await Client.PostAsync("/token", content);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain("invalid_grant"));
            }
        }

        [Test]
        public async Task GivenAnUnknownToken_WhenRevokingWithAValidClient_ThenTheRequestSucceeds()
        {
            string clientId = await OAuthTestClient.RegisterClientAsync(Client, RedirectUri, "memories");

            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["client_id"] = clientId,
                ["token"] = "not-a-real-refresh-token"
            });

            using HttpResponseMessage response = await Client.PostAsync("/revoke", content);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        [Test]
        public async Task GivenAnUnknownClient_WhenAuthorising_ThenBadRequestIsReturned()
        {
            using FormUrlEncodedContent content = new(new Dictionary<string, string>
            {
                ["response_type"] = "code",
                ["client_id"] = "unknown-client",
                ["redirect_uri"] = RedirectUri,
                ["scope"] = "memories",
                ["code_challenge"] = OAuthTestClient.CreateCodeChallenge(OAuthTestClient.CreateCodeVerifier()),
                ["code_challenge_method"] = "S256",
                ["resource"] = IntegrationTestApplicationFactory.ApiResource
            });

            using HttpResponseMessage response = await Client.PostAsync("/authorize", content);
            string body = await response.Content.ReadAsStringAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
                Assert.That(body, Does.Contain("invalid_request"));
            }
        }

        private async Task<HttpResponseMessage> RegisterAsync(string scope)
        {
            string payload = "{" +
                "\"client_name\":\"ChatGPT\",\"redirect_uris\":[\"" + RedirectUri + "\"]," +
                "\"grant_types\":[\"authorization_code\",\"refresh_token\"]," +
                $"\"scope\":[\"{string.Join("\",\"", scope.Split(' '))}\"],\"token_endpoint_auth_method\":\"none\"}}";

            using StringContent content = new(payload, Encoding.UTF8, "application/json");
            return await Client.PostAsync("/register", content);
        }
    }
}
