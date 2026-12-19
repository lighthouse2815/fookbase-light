using CloudinaryDotNet;
using Fookbase.Api.Modules.Ai.Config;
using Fookbase.Api.Modules.Media.Entities;
using Google.GenAI;
using Google.GenAI.Types;

namespace Fookbase.Api.Modules.Ai.Services;

public sealed class AiImageEmbeddingService(
    IHttpClientFactory httpClientFactory,
    Cloudinary cloudinary,
    AiChatOptions options)
{
    internal async Task<float[]> CreateAsync(MediaAsset asset, CancellationToken cancellationToken)
        => await CreateAsync(await DownloadAsync(asset, cancellationToken), cancellationToken);

    internal async Task<Part> DownloadAsync(MediaAsset asset, CancellationToken cancellationToken)
    {
        // Convert and resize in the existing image store; the embedding API accepts JPEG/PNG only.
        var external = asset.ObjectKey.StartsWith("seed-external/", StringComparison.Ordinal);
        var url = external ? asset.Url : cloudinary.Api.UrlImgUp.Secure(true)
            .Type("authenticated").Signed(true)
            .Transform(new Transformation().Width(1024).Height(1024).Crop("limit"))
            .Format("jpg").BuildUrl(asset.ObjectKey);
        using var download = httpClientFactory.CreateClient("ai-image-download");
        using var response = await download.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var mimeType = external ? response.Content.Headers.ContentType?.MediaType : "image/jpeg";
        if (mimeType is not ("image/jpeg" or "image/png"))
        {
            throw new InvalidDataException("Ảnh tìm kiếm phải có định dạng JPEG hoặc PNG.");
        }

        await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return new Part { InlineData = new Blob { Data = bytes, MimeType = mimeType } };
    }

    internal async Task<float[]> CreateAsync(Part image, CancellationToken cancellationToken)
    {
        using var client = new Client(
            vertexAI: false,
            apiKey: options.Gemini.ApiKey,
            httpOptions: new HttpOptions
            {
                BaseUrl = options.Gemini.ApiBaseUrl.TrimEnd('/'),
                ApiVersion = "v1beta",
                RetryOptions = new HttpRetryOptions { Attempts = 1 }
            },
            clientOptions: new ClientOptions
            {
                HttpClientFactory = () => httpClientFactory.CreateClient("ai-chat-gemini")
            });
        var result = await client.Models.EmbedContentAsync(options.ImageSearch.Model,
            new Content { Parts = [image] },
            new EmbedContentConfig { OutputDimensionality = 768 }, cancellationToken);
        var values = result.Embeddings?.SingleOrDefault()?.Values;
        if (values is not { Count: 768 } || values.Any(value => !double.IsFinite(value)))
        {
            throw new InvalidOperationException("Gemini returned an invalid image embedding.");
        }

        var norm = Math.Sqrt(values.Sum(value => (double)value * value));
        if (!double.IsFinite(norm) || norm <= 0)
        {
            throw new InvalidOperationException("Gemini returned an empty image embedding.");
        }

        return values.Select(value => (float)(value / norm)).ToArray();
    }
}
