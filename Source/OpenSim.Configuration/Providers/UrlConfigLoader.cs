/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using OpenSim.Configuration.Legacy;

namespace OpenSim.Configuration.Providers;

public sealed class UrlConfigurationException : Exception
{
    public UrlConfigurationException(string message, Exception? inner = null) : base(message, inner) { }
}

public sealed class UrlConfigLoaderOptions
{
    /// <summary>Plain <c>http://</c> sources are refused unless this is set (decision for the open HTTPS question).</summary>
    public bool AllowInsecureHttp { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Responses larger than this are rejected.</summary>
    public long MaxContentBytes { get; set; } = 4 * 1024 * 1024;

    /// <summary>Optional <c>Authorization</c> header value (for example <c>Bearer ...</c>); never logged.</summary>
    public string? AuthorizationHeader { get; set; }
}

/// <summary>
/// Fetches a configuration document over HTTP(S) and converts it to <see cref="IniData"/>.
/// The format is chosen from the response content type, falling back to the URL extension:
/// JSON, Nini XML, or legacy INI. Fails closed: any error (timeout, non-success status,
/// oversize, malformed content, disallowed scheme) throws <see cref="UrlConfigurationException"/>.
/// </summary>
public sealed class UrlConfigLoader
{
    private readonly HttpClient? _client;
    private readonly UrlConfigLoaderOptions _options;

    public UrlConfigLoader(UrlConfigLoaderOptions? options = null, HttpClient? client = null)
    {
        _options = options ?? new UrlConfigLoaderOptions();
        _client = client;
    }

    public static bool IsHttpUri(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    public IniData Load(string url, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
        => LoadAsync(url, sectionComparer, keyComparer).GetAwaiter().GetResult();

    public async Task<IniData> LoadAsync(string url, StringComparer? sectionComparer = null, StringComparer? keyComparer = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsHttpUri(url))
            throw new UrlConfigurationException($"Not an http(s) URL: {url}");

        var uri = new Uri(url);
        if (uri.Scheme == Uri.UriSchemeHttp && !_options.AllowInsecureHttp)
            throw new UrlConfigurationException(
                $"Refusing to load configuration over plain http: {uri.GetLeftPart(UriPartial.Path)} (set AllowInsecureHttp to override)");

        HttpClient client = _client ?? new HttpClient();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_options.Timeout);

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (!string.IsNullOrEmpty(_options.AuthorizationHeader))
                request.Headers.TryAddWithoutValidation("Authorization", _options.AuthorizationHeader);

            using HttpResponseMessage response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                throw new UrlConfigurationException($"Configuration request failed with HTTP {(int)response.StatusCode}: {uri.GetLeftPart(UriPartial.Path)}");

            if (response.Content.Headers.ContentLength is long length && length > _options.MaxContentBytes)
                throw new UrlConfigurationException($"Configuration response too large ({length} bytes): {uri.GetLeftPart(UriPartial.Path)}");

            string body = await ReadLimitedAsync(response.Content, cts.Token).ConfigureAwait(false);
            string? mediaType = response.Content.Headers.ContentType?.MediaType;
            return Parse(body, DetectFormat(mediaType, uri), sectionComparer, keyComparer, uri.GetLeftPart(UriPartial.Path));
        }
        catch (UrlConfigurationException)
        {
            throw;
        }
        catch (OperationCanceledException e)
        {
            throw new UrlConfigurationException($"Timed out loading configuration from {uri.GetLeftPart(UriPartial.Path)}", e);
        }
        catch (Exception e) when (e is HttpRequestException or FormatException or ArgumentException or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            throw new UrlConfigurationException($"Could not load configuration from {uri.GetLeftPart(UriPartial.Path)}: {e.Message}", e);
        }
        finally
        {
            if (_client is null)
                client.Dispose();
        }
    }

    private async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken token)
    {
        await using Stream stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > _options.MaxContentBytes)
                throw new UrlConfigurationException("Configuration response exceeded the maximum allowed size");
        }
        return System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    internal enum Format { Ini, Json, Xml }

    private static Format DetectFormat(string? mediaType, Uri uri)
    {
        if (mediaType is not null)
        {
            if (mediaType.Contains("json", StringComparison.OrdinalIgnoreCase)) return Format.Json;
            if (mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase)) return Format.Xml;
        }

        string ext = Path.GetExtension(uri.AbsolutePath);
        if (ext.Equals(".json", StringComparison.OrdinalIgnoreCase)) return Format.Json;
        if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase)) return Format.Xml;
        return Format.Ini;
    }

    private static IniData Parse(string body, Format format, StringComparer? sectionComparer, StringComparer? keyComparer, string source)
        => format switch
        {
            Format.Json => JsonConfigFormat.Parse(body, sectionComparer, keyComparer),
            Format.Xml => NiniXmlFormat.Parse(body, sectionComparer, keyComparer),
            _ => LegacyIniParser.Parse(body, source, sectionComparer, keyComparer)
        };
}
