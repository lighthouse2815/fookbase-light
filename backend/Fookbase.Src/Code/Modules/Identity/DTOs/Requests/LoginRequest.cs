using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record LoginRequest(

    [Required(ErrorMessage = "Nhập tên người dùng, email hoặc số điện thoại.")]
    [TrimmedStringLength(50, ErrorMessage = "Tên người dùng không được vượt quá {1} ký tự.")]
    [RegularExpression(@"\A(?>\s*)(?:[A-Za-z0-9._+\-]+|[^@\s][^@\r\n]*@[^@\r\n]*[^@\s]|(?>[.\s()\-]*)(?:0|(?:\+(?>[.\s()\-]*))?8(?>[.\s()\-]*)4)(?>[.\s()\-]*)[35789](?:(?>[.\s()\-]*)\d){8}(?>[.\s()\-]*))?\s*\z",
        ErrorMessage = "Tên người dùng, email hoặc số điện thoại không hợp lệ.")]
    string Identifier,

    [Required(ErrorMessage = "Mật khẩu là bắt buộc.")]
    string Password);
