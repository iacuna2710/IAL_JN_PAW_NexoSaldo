using System.ComponentModel.DataAnnotations;
using PAW_Jueves.Models;
using PAW_Jueves.Services;

namespace PAW_Jueves.Tests;

public class RecuperacionPerfilTests
{
    [Theory]
    [InlineData(null, "?")]
    [InlineData("  ", "?")]
    [InlineData("Ana", "A")]
    [InlineData(" Ana  Pérez ", "AP")]
    [InlineData("Ana María Pérez Mora", "AP")]
    [InlineData("Érica Álvarez", "ÉÁ")]
    public void Iniciales_AdmiteNombresVaciosYCompuestos(string? nombre, string esperado) =>
        Assert.Equal(esperado, InicialesPerfil.Obtener(nombre));

    [Fact]
    public void Recuperacion_ExigeTokenYConfirmacion()
    {
        var model = new ChangePasswordRequestModel { ContrasennaNueva = "NuevaClave123", ConfirmarContrasenna = "distinta" };
        var errores = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(model, new ValidationContext(model), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(model.Token)));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(model.ConfirmarContrasenna)));
    }
}
