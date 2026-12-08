using System.ComponentModel.DataAnnotations;

namespace EtheriT.Coker.Web.Platform.Models;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "請輸入帳號。")]
    public string UserName { get; set; } = string.Empty;

    [Required(ErrorMessage = "請輸入密碼。")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}
