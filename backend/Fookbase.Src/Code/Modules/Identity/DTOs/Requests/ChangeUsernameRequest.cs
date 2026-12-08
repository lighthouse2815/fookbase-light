using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record ChangeUsernameRequest(
    [Required(ErrorMessage = "Tên người dùng là bắt buộc.")]
    [TrimmedStringLength(50, ErrorMessage = "Tên người dùng không được vượt quá {1} ký tự.")]
    [RegularExpression(@"\A(?>\s*)(?!(?>[.\s()\-]*)(?:0|(?:\+(?>[.\s()\-]*))?8(?>[.\s()\-]*)4)(?>[.\s()\-]*)[35789](?:(?>[.\s()\-]*)\d){8}(?>[.\s()\-]*)\z)[A-Za-z0-9._+\-]*\s*\z",
        ErrorMessage = "Tên người dùng chỉ được chứa chữ cái A–Z, chữ số và các dấu ., _, -, +. Không dùng email hoặc số điện thoại làm tên người dùng.")]
    string Username);
