using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using VirtoCommerce.Skyflow.Core.Models;
using VirtoCommerce.Skyflow.Core.Services;
using VirtoCommerce.Skyflow.Data.Services;
using Xunit;

namespace VirtoCommerce.Skyflow.Tests;

[Trait("Category", "Unit")]
public class SkyflowAuthorizationHandlerTests
{
    private const string GatewayUri = "https://vault-id.gateway.skyflowapis.com";
    private const string AccessToken = "access-token";
    private const string ConnectionAuthorizationHeader = "X-Skyflow-Authorization";
    private const string AuthorizationHeader = "Authorization";

    [Fact]
    public async Task SendAsync_GatewayRoute_AddsTheConnectionToken()
    {
        var (invoker, inner, _) = CreateInvoker(GatewayUri);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"{GatewayUri}/v1/gateway/outboundRoutes/route-id/xml/v1/request.api"), TestContext.Current.CancellationToken);

        Assert.Equal(AccessToken, inner.Request.Headers.GetValues(ConnectionAuthorizationHeader).Single());
    }

    [Fact]
    public void Send_GatewayRoute_AddsTheConnectionToken()
    {
        var (invoker, inner, _) = CreateInvoker(GatewayUri);

        invoker.Send(new HttpRequestMessage(HttpMethod.Post, $"{GatewayUri}/v1/gateway/outboundRoutes/route-id"), TestContext.Current.CancellationToken);

        Assert.Equal(AccessToken, inner.Request.Headers.GetValues(ConnectionAuthorizationHeader).Single());
    }

    [Fact]
    public async Task SendAsync_GatewayRoute_DoesNotSendTheTokenInTheAuthorizationHeader()
    {
        var (invoker, inner, _) = CreateInvoker(GatewayUri);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"{GatewayUri}/v1/gateway/outboundRoutes/route-id"), TestContext.Current.CancellationToken);

        Assert.False(inner.Request.Headers.Contains(AuthorizationHeader));
    }

    [Theory]
    [InlineData("https://apitest.authorize.net/xml/v1/request.api")]
    [InlineData("https://vault-id.gateway.skyflowapis.com.other.example/v1/gateway/outboundRoutes/route-id")]
    [InlineData("http://vault-id.gateway.skyflowapis.com/v1/gateway/outboundRoutes/route-id")]
    [InlineData("https://vault-id.gateway.skyflowapis.com:8443/v1/gateway/outboundRoutes/route-id")]
    public async Task SendAsync_OtherHost_DoesNotAddTheToken(string url)
    {
        var (invoker, inner, skyflowClient) = CreateInvoker(GatewayUri);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, url), TestContext.Current.CancellationToken);

        Assert.False(inner.Request.Headers.Contains(ConnectionAuthorizationHeader));
        Assert.False(inner.Request.Headers.Contains(AuthorizationHeader));
        Assert.Equal(0, skyflowClient.TokenRequests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    public async Task SendAsync_GatewayNotConfigured_DoesNotAddTheToken(string gatewayUri)
    {
        var (invoker, inner, skyflowClient) = CreateInvoker(gatewayUri);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, $"{GatewayUri}/v1/gateway/outboundRoutes/route-id"), TestContext.Current.CancellationToken);

        Assert.False(inner.Request.Headers.Contains(ConnectionAuthorizationHeader));
        Assert.False(inner.Request.Headers.Contains(AuthorizationHeader));
        Assert.Equal(0, skyflowClient.TokenRequests);
    }

    [Theory]
    [InlineData("https://VAULT-ID.gateway.skyflowapis.com/v1/gateway/outboundRoutes/route-id")]
    [InlineData("https://vault-id.gateway.skyflowapis.com:443/v1/gateway/outboundRoutes/route-id")]
    public async Task SendAsync_EquivalentGatewayHost_AddsTheConnectionToken(string url)
    {
        var (invoker, inner, _) = CreateInvoker(GatewayUri);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Post, url), TestContext.Current.CancellationToken);

        Assert.Equal(AccessToken, inner.Request.Headers.GetValues(ConnectionAuthorizationHeader).Single());
    }

    [Fact]
    public async Task SendAsync_RequestWithConnectionHeader_KeepsOnlyTheConfiguredToken()
    {
        var (invoker, inner, _) = CreateInvoker(GatewayUri);
        var request = new HttpRequestMessage(HttpMethod.Post, $"{GatewayUri}/v1/gateway/outboundRoutes/route-id");
        request.Headers.Add(ConnectionAuthorizationHeader, "other-token");

        await invoker.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(AccessToken, inner.Request.Headers.GetValues(ConnectionAuthorizationHeader).Single());
    }

    private static (HttpMessageInvoker Invoker, CapturingHandler Inner, FakeSkyflowClient SkyflowClient) CreateInvoker(string gatewayUri)
    {
        var skyflowClient = FakeSkyflowClient.Create();
        var options = Options.Create(new SkyflowOptions { GatewayUri = gatewayUri, IntegrationsAccount = new SkyflowServiceAccountOptions() });
        var inner = new CapturingHandler();
        var handler = new SkyflowAuthorizationHandler(skyflowClient.Client, options) { InnerHandler = inner };

        return (new HttpMessageInvoker(handler), inner, skyflowClient);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage Request { get; private set; }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(Send(request, cancellationToken));
        }
    }

    /// <summary>
    /// Returns a fixed token. Built with DispatchProxy, so it keeps compiling when the client interface grows.
    /// </summary>
    public class FakeSkyflowClient : DispatchProxy
    {
        public int TokenRequests { get; private set; }

        public ISkyflowClient Client { get; private set; }

        public static FakeSkyflowClient Create()
        {
            var client = Create<ISkyflowClient, FakeSkyflowClient>();
            var fake = (FakeSkyflowClient)(object)client;
            fake.Client = client;
            return fake;
        }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod?.Name == nameof(ISkyflowClient.GetBearerToken))
            {
                TokenRequests++;
                return Task.FromResult(new SkyflowBearerTokenResponse { AccessToken = AccessToken });
            }

            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
