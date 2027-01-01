using System.ComponentModel.DataAnnotations;

namespace PAW_Jueves.Models;

public sealed class ChangePasswordRequestModel
{
    [Required(ErrorMessage = "El enlace no es válido. Solicite uno nuevo."), StringLength(1024)]
    public string Token { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña nueva es obligatoria")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Use entre 8 y 100 caracteres.")]
    [DataType(DataType.Password)]
    public string ContrasennaNueva { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirme su contraseña")]
    [Compare(nameof(ContrasennaNueva), ErrorMessage = "Las contraseñas no coinciden")]
    [DataType(DataType.Password)]
    public string ConfirmarContrasenna { get; set; } = string.Empty;
}
