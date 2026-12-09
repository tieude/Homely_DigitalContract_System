using System.Text.Json.Serialization;

namespace Homely.Client.Shared.Dtos;

public sealed class PagedResult<T>
{
    [JsonPropertyName("items")]
    public List<T> Items { get; set; } = new();

    [JsonPropertyName("total")]
    public long Total { get; set; }

    [JsonPropertyName("page")]
    public int Page { get; set; } = 1;

    [JsonPropertyName("page_size")]
    public int PageSize { get; set; } = 20;
}

public sealed class MessageResponse
{
    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}
