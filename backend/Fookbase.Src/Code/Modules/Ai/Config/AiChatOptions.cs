namespace Fookbase.Api.Modules.Ai.Config;

public sealed class AiChatOptions
{
    public const string SectionName = "AiChat";

    public bool Enabled { get; init; }

    public AiChatProviderOptions Gemini { get; init; } = new()
    {
        ApiBaseUrl = "https://generativelanguage.googleapis.com/",
        Model = "gemini-3.5-flash-lite"
    };

    public string Instructions { get; init; } =
        "Bạn là trợ lý AI của Fookbase. Trả lời hữu ích, rõ ràng và bằng ngôn ngữ người dùng sử dụng.";
    public int RequestTimeoutSeconds { get; init; } = 45;
    public int MaximumInputCharacters { get; init; } = 4_000;
    public int MaximumHistoryMessages { get; init; } = 10;
    public AiImageSearchOptions ImageSearch { get; init; } = new();

    public void Validate()
    {
        if (!Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Instructions) ||
            RequestTimeoutSeconds is < 1 or > 120 ||
            MaximumInputCharacters is < 1 or > 20_000 ||
            MaximumHistoryMessages is < 0 or > 30)
        {
            throw new InvalidOperationException("Cấu hình trò chuyện AI nằm ngoài giới hạn được hỗ trợ.");
        }

        if (string.IsNullOrWhiteSpace(Gemini.ApiKey))
        {
            throw new InvalidOperationException("Cần cấu hình khóa API Gemini: AiChat:Gemini:ApiKey.");
        }

        Gemini.Validate();
        if (ImageSearch.Enabled && (string.IsNullOrWhiteSpace(ImageSearch.Model) || ImageSearch.Model.Length > 180 ||
            !double.IsFinite(ImageSearch.MinimumSimilarity) || ImageSearch.MinimumSimilarity is < 0 or > 1 ||
            ImageSearch.CandidateLimit is < 5 or > 20))
        {
            throw new InvalidOperationException("Cấu hình tìm kiếm ảnh AI không hợp lệ.");
        }
    }
}

public sealed class AiImageSearchOptions
{
    public bool Enabled { get; init; } = true;
    public string Model { get; init; } = "gemini-embedding-2";
    public double MinimumSimilarity { get; init; } = 0.5;
    public int CandidateLimit { get; init; } = 20;

    // Include preprocessing and dimension in the key so changing models rebuilds the index.
    internal string IndexKey => $"{Model}:768:jpeg-v1";
}

public sealed class AiChatProviderOptions
{
    public string ApiKey { get; init; } = string.Empty;
    public string ApiBaseUrl { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ApiKey) || string.IsNullOrWhiteSpace(Model) ||
            !Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(baseUri.Host))
        {
            throw new InvalidOperationException("Gemini cần có khóa API, mô hình và URL gốc HTTPS tuyệt đối hợp lệ.");
        }
    }
}
