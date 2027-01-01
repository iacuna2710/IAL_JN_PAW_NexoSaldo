using PAW_Jueves_API.Services;

namespace PAW_Jueves_API.Tests;

/// <summary>El correo de solicitud atendida no debe dejar pasar HTML del título ni de la solución.</summary>
public class CorreoSolicitudTests
{
    private const string Plantilla = "{{NOMBRE}}|{{ID}}|{{TITULO}}|{{SOLUCION}}";

    [Fact]
    public void RellenaTodosLosCampos() =>
        Assert.Equal("Ana|7|Ayuda|Listo", CorreoService.ArmarSolicitudAtendida(Plantilla, "Ana", 7, "Ayuda", "Listo"));

    [Fact]
    public void CodificaHtmlDeUsuarioYAdmin()
    {
        var html = CorreoService.ArmarSolicitudAtendida(Plantilla, "Ana", 7, "<b>x</b>", "<script>alert(1)</script>");

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void LaPlantillaRealTieneTodosLosMarcadores()
    {
        var plantilla = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Template", "SolicitudAtendida.html"));
        var html = CorreoService.ArmarSolicitudAtendida(plantilla, "Ana", 7, "Ayuda", "Listo");

        Assert.DoesNotContain("{{", html);
        Assert.Contains("Ayuda", html);
    }
}
