using MonitorSSH.Core.Deteccion;
using MonitorSSH.Core.Modelos;
using Xunit;

namespace MonitorSSH.Tests;

public class AnalizadorEventoPowerShellTests
{
    private const string Xml4104 = """
        <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'>
          <System>
            <EventID>4104</EventID>
            <TimeCreated SystemTime='2026-01-02T03:04:05.0000000Z' />
            <Execution ProcessID='4321' ThreadID='99' />
          </System>
          <EventData>
            <Data Name='MessageNumber'>1</Data>
            <Data Name='MessageTotal'>1</Data>
            <Data Name='ScriptBlockText'>Write-Output 'hola'</Data>
            <Data Name='ScriptBlockId'>11111111-2222-3333-4444-555555555555</Data>
            <Data Name='Path'>C:\scripts\demo.ps1</Data>
          </EventData>
        </Event>
        """;

    [Fact]
    public void Evento4104Valido_GeneraAlertaConGuionYRuta()
    {
        bool ok = AnalizadorEventoPowerShell.TryParse(Xml4104, out EventoMonitor? evento);

        Assert.True(ok);
        Assert.NotNull(evento);
        Assert.Equal(CategoriaEvento.PowerShell, evento!.Categoria);
        Assert.Equal(OrigenEvento.RegistroEventosWindows, evento.Origen);
        Assert.Equal(NivelEvento.Advertencia, evento.Nivel);
        Assert.True(evento.EsAlerta);
        Assert.Equal(4104, evento.IdEvento);
        Assert.Equal(4321, evento.ProcesoId);
        Assert.Equal("Write-Output 'hola'", evento.Guion);
        Assert.Equal("C:\\scripts\\demo.ps1", evento.RutaGuion);
        Assert.Contains("4104", evento.Titulo);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), evento.MarcaTiempo.ToUniversalTime());
    }

    [Fact]
    public void FragmentoPosterior_SeRegistraSinAlerta()
    {
        string xml = Xml4104
            .Replace("<Data Name='MessageNumber'>1</Data>", "<Data Name='MessageNumber'>2</Data>")
            .Replace("<Data Name='MessageTotal'>1</Data>", "<Data Name='MessageTotal'>3</Data>");

        bool ok = AnalizadorEventoPowerShell.TryParse(xml, out EventoMonitor? evento);

        Assert.True(ok);
        Assert.NotNull(evento);
        Assert.False(evento!.EsAlerta);
        Assert.Equal(NivelEvento.Informacion, evento.Nivel);
        Assert.Contains("Fragmento 2/3", evento.Titulo);
    }

    [Fact]
    public void EventoDeOtroId_SeRechaza()
    {
        string xml = Xml4104.Replace("<EventID>4104</EventID>", "<EventID>4103</EventID>");

        Assert.False(AnalizadorEventoPowerShell.TryParse(xml, out EventoMonitor? evento));
        Assert.Null(evento);
    }

    [Fact]
    public void XmlInvalido_SeRechazaSinLanzar()
    {
        Assert.False(AnalizadorEventoPowerShell.TryParse("<Event><System>", out _));
        Assert.False(AnalizadorEventoPowerShell.TryParse(string.Empty, out _));
    }
}
