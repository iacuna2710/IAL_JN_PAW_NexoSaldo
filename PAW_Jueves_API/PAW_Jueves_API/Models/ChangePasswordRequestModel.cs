using System.ComponentModel.DataAnnotations;

namespace PAW_Jueves_API.Models;

public sealed class ChangePasswordRequestModel
{
    [Required, StringLength(1024)]
    public string Token { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 8)]
    public string ContrasennaNueva { get; set; } = string.Empty;

    [Required, Compare(nameof(ContrasennaNueva))]
    public string ConfirmarContrasenna { get; set; } = string.Empty;
}
