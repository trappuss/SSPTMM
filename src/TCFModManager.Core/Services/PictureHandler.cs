using System.Net;

namespace TCFModManager.Core.Services;

//
// Fork (1.5.1): what pictures are downloaded through. Redirects are followed here, one at a time, so
// an address on another host that leads to sp-mod.com stops short of it - see SitePictures. The
// inner handler must not follow them itself.
//
public sealed class PictureHandler(HttpMessageHandler? inner = null)
    : DelegatingHandler(inner ?? new HttpClientHandler { AllowAutoRedirect = false })
{
    private const int MostRedirects = 10;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var hop = 0; ; hop++)
        {
            if (SitePictures.IsSites(request.RequestUri?.AbsoluteUri))
                return new HttpResponseMessage(HttpStatusCode.Forbidden) { RequestMessage = request };

            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location is not { } location) return response;

            var next = location.IsAbsoluteUri ? location : new Uri(request.RequestUri!, location);

            // As HttpClientHandler has it: never from https to anything else, and not for ever.
            var allowed = next.Scheme == Uri.UriSchemeHttps
                || (next.Scheme == Uri.UriSchemeHttp && request.RequestUri!.Scheme == Uri.UriSchemeHttp);
            if (!allowed || hop >= MostRedirects) return response;

            response.Dispose();
            request.RequestUri = next;
        }
    }
}
