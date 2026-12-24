using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Providers.Matching;

namespace MediaBrowser.Providers.Plugins.AcoustId.Api;

/// <summary>
/// Calculates fingerprints and searches for them.
/// </summary>
public sealed class AcoustIdClient : IDisposable
{
    private readonly IMediaEncoder _mediaEncoder;
    private readonly RateLimitedClient _client;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcoustIdClient"/> class.
    /// </summary>
    /// <param name="mediaEncoder">The media encoder.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public AcoustIdClient(IMediaEncoder mediaEncoder, IHttpClientFactory httpClientFactory)
    {
        _mediaEncoder = mediaEncoder;

        // AcoustID allows 3 requests per second
        _client = new RateLimitedClient(httpClientFactory, TimeSpan.FromMilliseconds(400));
    }

    /// <summary>
    /// Searches for the recordings of a file.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="duration">The duration of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The results.</returns>
    public async Task<IReadOnlyList<AcoustIdResult>> LookupAsync(string path, TimeSpan duration, CancellationToken cancellationToken)
    {
        var configuration = AcoustIdPlugin.Instance!.Configuration;
        var fingerprint = await GetFingerprintAsync(path, cancellationToken).ConfigureAwait(false);
        var response = await _client.SendAsync<AcoustIdResponse>(
            () => new HttpRequestMessage(HttpMethod.Post, configuration.Server + "/v2/lookup")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client"] = configuration.ApiKey,
                    ["format"] = "json",
                    ["meta"] = "recordings sources",
                    ["duration"] = Math.Round(duration.TotalSeconds).ToString(CultureInfo.InvariantCulture),
                    ["fingerprint"] = fingerprint
                })
            },
            cancellationToken).ConfigureAwait(false);

        return response?.Results ?? [];
    }

    /// <inheritdoc />
    public void Dispose()
        => _client.Dispose();

    private async Task<string> GetFingerprintAsync(string path, CancellationToken cancellationToken)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(_mediaEncoder.EncoderPath)
        {
            // The database only contains fingerprints of the first two minutes
            ArgumentList = { "-v", "error", "-nostdin", "-i", "file:" + path, "-map", "0:a:0", "-t", "120", "-f", "chromaprint", "-fp_format", "base64", "-" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        process.Start();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var fingerprint = (await output.ConfigureAwait(false)).Trim();
            return process.ExitCode == 0 && fingerprint.Length > 0
                ? fingerprint
                : throw new InvalidOperationException($"FFmpeg can't calculate the fingerprint: {await error.ConfigureAwait(false)}");
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
    }
}
