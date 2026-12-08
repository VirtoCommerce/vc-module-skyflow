using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using VirtoCommerce.Skyflow.Core.Models;
using VirtoCommerce.Skyflow.Core.Services;

namespace VirtoCommerce.Skyflow.Data.Services
{
    public class SkyflowAuthorizationHandler : DelegatingHandler
    {
        private const string ConnectionAuthorizationHeader = "X-Skyflow-Authorization";

        private readonly ISkyflowClient _skyflowClient;
        private readonly SkyflowOptions _options;

        public SkyflowAuthorizationHandler(ISkyflowClient skyflowClient, IOptions<SkyflowOptions> options)
        {
            _options = options.Value;
            _skyflowClient = skyflowClient;
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            SetHeadersAsync(request).GetAwaiter().GetResult();
            return base.Send(request, cancellationToken);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await SetHeadersAsync(request);
            return await base.SendAsync(request, cancellationToken);
        }

        private async Task SetHeadersAsync(HttpRequestMessage request)
        {
            if (!IsGatewayRequest(request))
            {
                return;
            }

            var token = await _skyflowClient.GetBearerToken(_options.IntegrationsAccount);

            // The connection token goes only in the Skyflow header: the gateway forwards the other headers to the payment provider.
            request.Headers.Remove(ConnectionAuthorizationHeader);
            request.Headers.Add(ConnectionAuthorizationHeader, token.AccessToken);
            request.Headers.Add("User-Agent", "VirtoCommerce/3.0");
        }

        /// <summary>
        /// The connection token is attached only to requests for the configured Skyflow gateway (same scheme, host and port).
        /// </summary>
        protected virtual bool IsGatewayRequest(HttpRequestMessage request)
        {
            return request.RequestUri is { IsAbsoluteUri: true } requestUri
                && Uri.TryCreate(_options.GatewayUri, UriKind.Absolute, out var gatewayUri)
                && Uri.Compare(requestUri, gatewayUri, UriComponents.SchemeAndServer | UriComponents.StrongPort, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
        }
    }
}
