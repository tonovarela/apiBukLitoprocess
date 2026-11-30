using System.Net;
using apiBukLitoprocess.Clases;
using apiBukLitoprocess.DTOs;
using apiBukLitoprocess.mappers;
using apiBukLitoprocess.Models;
using apiBukLitoprocess.repository.interfaces;
using apiBukLitoprocess.Services;
using Moq;
using Xunit;

namespace apiBukLitoprocess.Tests;

// Las pruebas que capturan la consola (EventLogger) no deben correr en paralelo con otras.
[CollectionDefinition("Consola", DisableParallelization = true)]
public class ConsolaCollection { }

/// <summary>
/// SPEC 03: conversión de #Solicitud a id_vacante y guardado en Buk.dbo.PersonalVacante
/// desde el webhook. Todos los datos son sintéticos.
/// </summary>
[Collection("Consola")]
public class PersonalVacanteTests
{
    private const long IdBuk = 12345;

    private static ColaboradorDTO ColaboradorConVacante(string idVacante) => new()
    {
        Nombre = "JUAN",
        ApellidoPaterno = "PEREZ",
        ApellidoMaterno = "LOPEZ",
        IdColaborador = "1001",
        CURP = "PELJ900101HDFRRN00",
        RFC = "PELJ900101AB1",
        Estatus = "activo",
        FechaNacimiento = "1990-01-01",
        EstadoCivil = "Soltero",
        Id_Vacante = idVacante
    };

    [Theory]
    [InlineData("298", 298)]
    [InlineData(" 298 ", 298)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("0", null)]
    [InlineData("-5", null)]
    [InlineData("12.5", null)]
    [InlineData("ABC", null)]
    [InlineData("99999999999", null)]
    public void ObtenerIdVacante_ConvierteSegunTabla(string valor, int? esperado)
    {
        Assert.Equal(esperado, ColaboradorConVacante(valor).ObtenerIdVacante());
    }

    // ---------- Webhook ----------

    private static Colaborador PersonalBD(string personal = "1001") => new()
    {
        Personal = personal,
        SueldoDiario = 1000m,
        ReportaA = "",
        Puesto = "ANALISTA",
        Departamento = "",
        CentroCostos = "",
        Jornada = ""
    };

    /// <param name="solicitud">Fragmento JSON del atributo #Solicitud, o null para omitirlo.</param>
    private static string JsonBuk(string? solicitud, string extra = "") => $$"""
    {
      "data": {
        "id": {{IdBuk}},
        "first_name": "Juan",
        "surname": "Perez",
        "second_surname": "Lopez",
        "rfc": "PELJ900101AB1",
        "status": "activo",
        {{extra}}
        "custom_attributes": { "idColaborador": "1001"{{(solicitud is null ? "" : $", \"#Solicitud\": {solicitud}")}} },
        "current_job": { "wage": 30000, "role": { "name": "Analista" } }
      }
    }
    """;

    private static ColaboradorService CrearServicio(
        string json,
        Mock<IColaboradorRepository> repositorio,
        Mock<IVacanteRepository>? vacantes,
        Mock<IHistorialRepository>? historial = null)
    {
        var httpClient = new HttpClient(new FakeBukHttpMessageHandler(HttpStatusCode.OK, json))
        {
            BaseAddress = new Uri("https://buk.fake/")
        };
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(httpClient);

        if (vacantes is null)
        {
            return new ColaboradorService(
                new RestClientService(factory.Object),
                repositorio.Object,
                new Mock<IAusenciaRepository>().Object,
                (historial ?? new Mock<IHistorialRepository>()).Object);
        }

        return new ColaboradorService(
            new RestClientService(factory.Object),
            repositorio.Object,
            new Mock<IAusenciaRepository>().Object,
            (historial ?? new Mock<IHistorialRepository>()).Object,
            vacanteRepository: vacantes.Object);
    }

    private static WebhookPayloadBody Payload(string eventType) => new()
    {
        EventType = eventType,
        TenantUrl = "https://buk.fake",
        EmployeeId = (int)IdBuk
    };

    private static Mock<IColaboradorRepository> RepositorioExistente(string personal = "1001")
    {
        var repositorio = new Mock<IColaboradorRepository>();
        repositorio.Setup(r => r.ObtenerPorUsuario(IdBuk.ToString())).ReturnsAsync(PersonalBD(personal));
        return repositorio;
    }

    private static void NoGuardo(Mock<IVacanteRepository> vacantes) =>
        vacantes.Verify(v => v.GuardarPersonalVacante(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>()), Times.Never);

    [Theory]
    [InlineData("employee_update")]
    [InlineData("job_movement")]
    public async Task Actualizacion_GuardaConPersonalDeIntelisis(string eventType)
    {
        // idColaborador en Buk ("1001") difiere a propósito de la clave real en Intelisis ("2002").
        var repositorio = RepositorioExistente("2002");
        var vacantes = new Mock<IVacanteRepository>();

        var resultado = await CrearServicio(JsonBuk("\"298\""), repositorio, vacantes).handleEventWebhook(Payload(eventType));

        Assert.False(resultado.IsError);
        vacantes.Verify(v => v.GuardarPersonalVacante(298, "2002", 12345), Times.Once);
    }

    [Fact]
    public async Task Alta_GuardaConClaveNueva()
    {
        var repositorio = new Mock<IColaboradorRepository>();
        repositorio.Setup(r => r.ObtenerPorUsuario(IdBuk.ToString())).ReturnsAsync((Colaborador?)null);
        repositorio.Setup(r => r.ObtenerSiguienteClavePersonal(It.IsAny<bool>())).ReturnsAsync(1500);
        var vacantes = new Mock<IVacanteRepository>();

        var resultado = await CrearServicio(JsonBuk("\"298\""), repositorio, vacantes).handleEventWebhook(Payload("employee_update"));

        Assert.False(resultado.IsError);
        repositorio.Verify(r => r.Insertar(It.IsAny<ColaboradorDTO>(), 1500), Times.Once);
        vacantes.Verify(v => v.GuardarPersonalVacante(298, "1500", 12345), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public async Task SolicitudVaciaOAusente_NoGuardaNiRegistraLog(string? solicitud)
    {
        var vacantes = new Mock<IVacanteRepository>();

        var (resultado, consola) = await ConConsolaCapturada(() =>
            CrearServicio(JsonBuk(solicitud), RepositorioExistente(), vacantes).handleEventWebhook(Payload("employee_update")));

        Assert.False(resultado.IsError);
        NoGuardo(vacantes);
        Assert.DoesNotContain("personal_vacante_omitida", consola);
    }

    [Fact]
    public async Task SolicitudNoNumerica_NoGuardaYRegistraLog()
    {
        var vacantes = new Mock<IVacanteRepository>();

        var (resultado, consola) = await ConConsolaCapturada(() =>
            CrearServicio(JsonBuk("\"ABC\""), RepositorioExistente(), vacantes).handleEventWebhook(Payload("employee_update")));

        Assert.False(resultado.IsError);
        NoGuardo(vacantes);
        Assert.Contains("personal_vacante_omitida", consola);
        Assert.Contains("ABC", consola);
    }

    [Fact]
    public async Task RepositorioFalla_WebhookContinuaYRegistraErrorEnBitacora()
    {
        var repositorio = RepositorioExistente();
        var vacantes = new Mock<IVacanteRepository>();
        vacantes.Setup(v => v.GuardarPersonalVacante(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>()))
                .ThrowsAsync(new InvalidOperationException("falla SQL"));

        var resultado = await CrearServicio(JsonBuk("\"298\""), repositorio, vacantes).handleEventWebhook(Payload("employee_update"));

        Assert.False(resultado.IsError);
        Assert.Equal(200, resultado.StatusCode);
        repositorio.Verify(r => r.Actualizar(It.IsAny<ColaboradorDTO>()), Times.Once);
        repositorio.Verify(r => r.InsertarBitacora(It.Is<BitacoraDTO>(b =>
            b.Estado == BitacoraEstado.Error && b.Detalle!.StartsWith("Error al guardar PersonalVacante"))), Times.Once);
        repositorio.Verify(r => r.InsertarBitacora(It.Is<BitacoraDTO>(b => b.Estado == BitacoraEstado.Exito)), Times.Once);
    }

    [Fact]
    public async Task Reingreso_NoGuarda()
    {
        var repositorio = new Mock<IColaboradorRepository>();
        repositorio.Setup(r => r.ObtenerPorRFC("PELJ900101AB1", false)).ReturnsAsync(PersonalBD());
        var historial = new Mock<IHistorialRepository>();
        historial.Setup(h => h.InsertarReingreso("1001")).ReturnsAsync("555");
        var vacantes = new Mock<IVacanteRepository>();

        var resultado = await CrearServicio(JsonBuk("\"298\""), repositorio, vacantes, historial).handleEventWebhook(Payload("employee_update"));

        Assert.False(resultado.IsError);
        historial.Verify(h => h.InsertarReingreso("1001"), Times.Once);
        NoGuardo(vacantes);
    }

    [Fact]
    public async Task JobTermination_NoGuarda()
    {
        var historial = new Mock<IHistorialRepository>();
        historial.Setup(h => h.InsertarBaja(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("99");
        var vacantes = new Mock<IVacanteRepository>();

        var resultado = await CrearServicio(JsonBuk("\"298\"", "\"active_until\": \"2026-11-20\","), RepositorioExistente(), vacantes, historial)
            .handleEventWebhook(Payload("job_termination"));

        Assert.False(resultado.IsError);
        historial.Verify(h => h.InsertarBaja(It.IsAny<string>(), It.IsAny<string>(), "1001"), Times.Once);
        NoGuardo(vacantes);
    }

    [Fact]
    public async Task SinVacanteRepository_ActualizacionTerminaCon200()
    {
        var repositorio = RepositorioExistente();

        var resultado = await CrearServicio(JsonBuk("\"298\""), repositorio, vacantes: null).handleEventWebhook(Payload("employee_update"));

        Assert.False(resultado.IsError);
        Assert.Equal(200, resultado.StatusCode);
        repositorio.Verify(r => r.Actualizar(It.IsAny<ColaboradorDTO>()), Times.Once);
    }

    private static async Task<(GetColaboradorResult resultado, string consola)> ConConsolaCapturada(Func<Task<GetColaboradorResult>> accion)
    {
        var original = Console.Out;
        using var escritor = new StringWriter();
        Console.SetOut(escritor);
        try
        {
            var resultado = await accion();
            return (resultado, escritor.ToString());
        }
        finally
        {
            Console.SetOut(original);
        }
    }
}
