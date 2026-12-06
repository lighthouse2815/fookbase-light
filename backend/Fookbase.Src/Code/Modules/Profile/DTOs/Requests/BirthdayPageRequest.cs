using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

public sealed class BirthdayPageRequest
{
    [Range(0, int.MaxValue)]
    public int Offset { get; init; }

    [Range(1, 100)]
    public int? Limit { get; init; }

    [StringLength(100)]
    public string? Search { get; init; }
}
