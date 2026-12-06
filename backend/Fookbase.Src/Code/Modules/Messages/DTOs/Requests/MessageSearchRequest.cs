using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record MessageSearchRequest(
    [FromQuery(Name = "q")]
    [Required(ErrorMessage = "Từ khóa tìm kiếm là bắt buộc.")]
    [TrimmedStringLength(200, MinimumLength = 1, ErrorMessage = "Từ khóa tìm kiếm phải có từ {2} đến {1} ký tự.")]
    string Query);
