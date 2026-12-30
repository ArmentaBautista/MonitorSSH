using System.Text;
using MonitorSSH.Core.Deteccion;
using Xunit;

namespace MonitorSSH.Tests;

public class ClasificadorPowerShellTests
{
    [Fact]
    public void ScriptConFile_SeDetectaComoGuion()
    {
        var resultado = ClasificadorPowerShell.Analizar(
            "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"C:\\Temp\\script.ps1\"",
            "powershell.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.False(resultado.EsConsolaInteractiva);
        Assert.Equal("C:\\Temp\\script.ps1", resultado.RutaGuion);
        Assert.Null(resultado.ComandoDecodificado);
    }

    [Fact]
    public void Command_SeDetectaComoGuion()
    {
        var resultado = ClasificadorPowerShell.Analizar(
            "pwsh -Command \"Get-Process | Select-Object -First 5\"",
            "pwsh.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.False(resultado.EsConsolaInteractiva);
        Assert.Null(resultado.RutaGuion);
    }

    [Fact]
    public void EncodedCommand_SeDecodifica()
    {
        const string comando = "Write-Host 'hola'";
        string codificado = Convert.ToBase64String(Encoding.Unicode.GetBytes(comando));

        var resultado = ClasificadorPowerShell.Analizar(
            $"powershell.exe -NoProfile -EncodedCommand {codificado}",
            "powershell.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.Equal(comando, resultado.ComandoDecodificado);
    }

    [Fact]
    public void ConsolaInteractiva_NoEsGuion()
    {
        var resultado = ClasificadorPowerShell.Analizar("powershell.exe -NoLogo -NoProfile", "powershell.exe");

        Assert.False(resultado.EsEjecucionDeGuion);
        Assert.True(resultado.EsConsolaInteractiva);
        Assert.Null(resultado.RutaGuion);
    }

    [Fact]
    public void SinLineaComandos_EsDesconocido()
    {
        var resultado = ClasificadorPowerShell.Analizar(null, "powershell.exe");

        Assert.False(resultado.EsEjecucionDeGuion);
        Assert.False(resultado.EsConsolaInteractiva);
    }

    [Fact]
    public void RutaPs1EntreComillasConEspacios_SeExtraeCompleta()
    {
        var resultado = ClasificadorPowerShell.Analizar(
            "powershell.exe -NoProfile \"C:\\Trabajo\\mi script.ps1\"",
            "powershell.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.Equal("C:\\Trabajo\\mi script.ps1", resultado.RutaGuion);
    }

    [Fact]
    public void RutaPs1DentroDeCommand_SeExtraeSinElComando()
    {
        var resultado = ClasificadorPowerShell.Analizar(
            "pwsh -Command \"Get-ChildItem C:\\scripts\\tarea.ps1\"",
            "pwsh.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.Equal("C:\\scripts\\tarea.ps1", resultado.RutaGuion);
    }

    [Fact]
    public void PowerShellIse_SeConsideraEjecucionDeGuion()
    {
        var resultado = ClasificadorPowerShell.Analizar("powershell_ise.exe", "powershell_ise.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.False(resultado.EsConsolaInteractiva);
    }

    [Fact]
    public void FormatoBase64Invalido_NoLanzaExcepcion()
    {
        var resultado = ClasificadorPowerShell.Analizar(
            "powershell.exe -EncodedCommand esto-no-es-base64",
            "powershell.exe");

        Assert.True(resultado.EsEjecucionDeGuion);
        Assert.Null(resultado.ComandoDecodificado);
    }
}
