using System.Text;
using System.Text.Json;
using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Shared.Observability;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;

namespace Fookbase.Api.Shared.Common;

internal sealed class ApiResponseMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (!ApiResponse.AppliesTo(context) || HttpMethods.IsHead(context.Request.Method) ||
            HttpMethods.IsOptions(context.Request.Method))
        {
            await next(context);
            return;
        }

        var response = context.Response;
        var originalBody = context.Features.GetRequiredFeature<IHttpResponseBodyFeature>();
        using var buffer = new JsonResponseBuffer(response, originalBody.Stream);
        // Keep the cached payload independent of the current request ID.
        context.Features.Set<IHttpResponseBodyFeature>(new JsonResponseBodyFeature(buffer, originalBody));
        try
        {
            await next(context);
        }
        finally
        {
            context.Features.Set(originalBody);
        }

        if (response.HasStarted)
        {
            return;
        }

        if (response.StatusCode == StatusCodes.Status204NoContent)
        {
            response.StatusCode = StatusCodes.Status200OK;
            response.ContentLength = null;
            await response.WriteAsJsonAsync(ApiResponse.Success(context), context.RequestAborted);
        }
        else if (buffer.HasJson)
        {
            using var document = JsonDocument.Parse(buffer.GetUtf8Json());
            var body = document.RootElement;
            response.ContentLength = null;
            if (IsApiResponse(body))
            {
                var envelope = body.Deserialize<ApiResponse<JsonElement?>>(JsonSerializerOptions.Web)!;
                await response.WriteAsJsonAsync(envelope with { RequestId = RequestCorrelation.GetId(context) },
                    context.RequestAborted);
            }
            else if (response.StatusCode >= StatusCodes.Status400BadRequest)
            {
                await response.WriteAsJsonAsync(FormatError(context, body), context.RequestAborted);
            }
            else
            {
                await response.WriteAsJsonAsync(ApiResponse.Success(body, context), context.RequestAborted);
            }
        }
    }

    private static bool IsApiResponse(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object &&
        body.TryGetProperty("success", out var success) && success.ValueKind is JsonValueKind.True or JsonValueKind.False &&
        body.TryGetProperty("data", out _) && body.TryGetProperty("error", out _) &&
        body.TryGetProperty("requestId", out var requestId) && requestId.ValueKind == JsonValueKind.String;

    private static ApiResponse<object?> FormatError(HttpContext context, JsonElement body)
    {
        var fallback = ApiResponse.GetErrorCode(context.Response.StatusCode);
        if (body.ValueKind != JsonValueKind.Object)
        {
            return ApiResponse.Failure(fallback.Code, fallback.Message, context);
        }

        var details = body.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object
            ? errors.Deserialize<Dictionary<string, string[]>>(JsonSerializerOptions.Web)
            : null;
        var code = ReadString(body, "code") ?? (details is null ? fallback.Code : ErrorCode.VALIDATION_FAILED.Code);
        var message = ReadString(body, "detail") ?? ReadString(body, "message")
            ?? (details is null ? ReadString(body, "title") ?? fallback.Message : ErrorCode.VALIDATION_FAILED.Message);
        return ApiResponse.Failure(code, message, context, details);
    }

    private static string? ReadString(JsonElement body, string name) =>
        body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed class JsonResponseBodyFeature(JsonResponseBuffer buffer, IHttpResponseBodyFeature originalBody)
        : StreamResponseBodyFeature(buffer, originalBody)
    {
        public override void DisableBuffering()
        {
            buffer.DisableBuffering();
            base.DisableBuffering();
        }

        public override Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken) =>
            PriorFeature!.SendFileAsync(path, offset, count, cancellationToken);
    }

    private sealed class JsonResponseBuffer(HttpResponse response, Stream originalBody) : Stream
    {
        private Stream? destination;
        private MemoryStream? json;
        private Encoding? encoding;

        public bool HasJson => json is { Length: > 0 };

        public void DisableBuffering() => destination ??= originalBody;

        private Stream Destination => destination ??= SelectDestination();

        private Stream SelectDestination()
        {
            if ((response.StatusCode is >= 300 and < 400 or StatusCodes.Status206PartialContent) ||
                response.Headers.ContainsKey(HeaderNames.ContentDisposition) ||
                response.Headers.ContainsKey(HeaderNames.ContentEncoding) ||
                !MediaTypeHeaderValue.TryParse(response.ContentType, out var contentType) ||
                !(contentType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                  contentType.Suffix.Equals("json", StringComparison.OrdinalIgnoreCase)))
            {
                return originalBody;
            }

            encoding = contentType.Encoding ?? Encoding.UTF8;
            return json = new MemoryStream();
        }

        public ReadOnlyMemory<byte> GetUtf8Json()
        {
            var bytes = json!.GetBuffer();
            var length = checked((int)json.Length);
            return encoding!.CodePage == Encoding.UTF8.CodePage
                ? bytes.AsMemory(0, length)
                : Encoding.Convert(encoding, Encoding.UTF8, bytes, 0, length);
        }

        public override void Flush() => Destination.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => Destination.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) => Destination.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            Destination.WriteAsync(buffer, cancellationToken);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Destination.WriteAsync(buffer, offset, count, cancellationToken);

        public override bool CanWrite => true;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                json?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
