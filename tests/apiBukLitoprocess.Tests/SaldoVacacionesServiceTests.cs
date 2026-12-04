using System.Net;
using apiBukLitoprocess.Clases;
using apiBukLitoprocess.DTOs;
using apiBukLitoprocess.repository.interfaces;
using apiBukLitoprocess.Services;
using Moq;
using Xunit;

namespace apiBukLitoprocess.Tests;

/// <summary>
/// Pruebas de SaldoVacacionesService.ObtenerSaldos con un Buk simulado por rutas
/// (FakeBukRutasHttpMessageHandler) y un repositorio mock. Todos los datos son sintéticos.
/// </summary>
public class SaldoVacacionesServiceTests
{
    private const string PrimeraPagina = "employees/active?page_size=100";

    private static SaldoVacacionesService CrearServicio(
        Func<HttpRequestMessage, (HttpStatusCode, string)> responder,
        out FakeBukRutasHttpMessageHandler handler,
        out Mock<ISaldoVacacionesRepository> repositorio,
        bool conRepositorio = true)
    {
        handler = new FakeBukRutasHttpMessageHandler(responder);
        return CrearServicio(handler, out repositorio, conRepositorio);
    }

    private static SaldoVacacionesService CrearServicio(
        IDictionary<string, (HttpStatusCode, string)> rutas,
        out FakeBukRutasHttpMessageHandler handler,
        out Mock<ISaldoVacacionesRepository> repositorio,
        bool conRepositorio = true)
    {
        handler = new FakeBukRutasHttpMessageHandler(rutas);
        return CrearServicio(handler, out repositorio, conRepositorio);
    }

    private static SaldoVacacionesService CrearServicio(
        FakeBukRutasHttpMessageHandler handler,
        out Mock<ISaldoVacacionesRepository> repositorio,
        bool conRepositorio)
    {
        var fakeHandler = handler;
        var factory = new Mock<IHttpClientFactory>();
        factory
            .Setup(f => f.CreateClient(It.IsAny<string>()))
            .Returns(() => new HttpClient(fakeHandler, disposeHandler: false)
            {
                BaseAddress = new Uri("https://buk.fake/api/v1/mexico/")
            });

        repositorio = new Mock<ISaldoVacacionesRepository>();
        return new SaldoVacacionesService(
            new RestClientService(factory.Object),
            conRepositorio ? repositorio.Object : null);
    }

    private static string Empleado(long? id)
    {
        var idJson = id is null ? "null" : id.Value.ToString();
        var sufijo = id?.ToString() ?? "x";
        return $$"""
        {
          "id": {{idJson}},
          "full_name": "Empleado Sintetico {{sufijo}}",
          "rfc": "XAXX010101000",
          "custom_attributes": { "idColaborador": "{{sufijo}}" }
        }
        """;
    }

    private static string Empleados(int totalPaginas, params long?[] ids) => $$"""
    {
      "pagination": { "next": null, "previous": null, "count": {{ids.Length}}, "total_pages": {{totalPaginas}} },
      "data": [ {{string.Join(",", ids.Select(Empleado))}} ]
    }
    """;

    private static string Vacaciones(long id, decimal c1) => $$"""
    {
      "employee_id": {{id}},
      "vacations": [ { "name": "vacaciones_litoprocess_c1", "stock": {{c1.ToString(System.Globalization.CultureInfo.InvariantCulture)}} } ]
    }
    """;

    private static string RutaVacaciones(long id) => $"employees/{id}/vacations_available";

    private static (HttpStatusCode, string) Ok(string body) => (HttpStatusCode.OK, body);

    [Fact]
    public async Task TresEmpleados_ConsultaSaldosYGuardaEnOrden()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 30, 10, 20)),
            [RutaVacaciones(30)] = Ok(Vacaciones(30, 3)),
            [RutaVacaciones(10)] = Ok(Vacaciones(10, 1)),
            [RutaVacaciones(20)] = Ok(Vacaciones(20, 2)),
        }, out var handler, out var repo);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Equal(new long[] { 30, 10, 20 }, resultado.Select(s => s.id));
        Assert.Equal(new decimal?[] { 3, 1, 2 }, resultado.Select(s => s.stock));
        Assert.Equal(1, handler.Contar(PrimeraPagina));
        Assert.Equal(3, handler.Contar("/vacations_available"));
        Assert.Equal(1, handler.Contar(RutaVacaciones(30)));
        Assert.Equal(1, handler.Contar(RutaVacaciones(10)));
        Assert.Equal(1, handler.Contar(RutaVacaciones(20)));
        repo.Verify(r => r.GuardarSaldos(It.Is<List<SaldoVacacionesDTO>>(l =>
            l.Count == 3 && l[0].id == 30 && l[1].id == 10 && l[2].id == 20)), Times.Once);
    }

    [Fact]
    public async Task DosPaginas_ConsultaSaldosDeAmbas()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(2, 1)),
            ["employees/active?page=2&page_size=100"] = Ok(Empleados(2, 2)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 1)),
            [RutaVacaciones(2)] = Ok(Vacaciones(2, 2)),
        }, out var handler, out _);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Equal(1, handler.Contar("employees/active?page=2&page_size=100"));
        Assert.Equal(new long[] { 1, 2 }, resultado.Select(s => s.id));
        Assert.Equal(1, handler.Contar(RutaVacaciones(1)));
        Assert.Equal(1, handler.Contar(RutaVacaciones(2)));
    }

    [Fact]
    public async Task Vacaciones404_EmpleadoConSaldosNullYSeGuarda()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 1, 2)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 5)),
            [RutaVacaciones(2)] = (HttpStatusCode.NotFound, """{"errors":["No se encontró el Colaborador"]}"""),
        }, out _, out var repo);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Equal(2, resultado.Count);
        var sinSaldos = resultado.Single(s => s.id == 2);
        Assert.Null(sinSaldos.stock);
        Assert.Null(sinSaldos.stock_vacaciones_litoprocess_c1);
        Assert.Null(sinSaldos.stock_vacaciones_litoprocess);
        Assert.Null(sinSaldos.stock_legales);
        repo.Verify(r => r.GuardarSaldos(It.Is<List<SaldoVacacionesDTO>>(l => l.Count == 2)), Times.Once);
    }

    [Fact]
    public async Task Vacaciones500_PropagaExcepcionYNoGuarda()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 1, 2)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 5)),
            [RutaVacaciones(2)] = (HttpStatusCode.InternalServerError, "{}"),
        }, out _, out var repo);

        await Assert.ThrowsAsync<HttpRequestException>(() => servicio.ObtenerSaldos());

        repo.Verify(r => r.GuardarSaldos(It.IsAny<List<SaldoVacacionesDTO>>()), Times.Never);
    }

    [Fact]
    public async Task EmpleadosActivos500_PropagaExcepcionYNoConsultaSaldos()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = (HttpStatusCode.InternalServerError, "{}"),
        }, out var handler, out var repo);

        await Assert.ThrowsAsync<HttpRequestException>(() => servicio.ObtenerSaldos());

        Assert.Equal(0, handler.Contar("/vacations_available"));
        repo.Verify(r => r.GuardarSaldos(It.IsAny<List<SaldoVacacionesDTO>>()), Times.Never);
    }

    [Fact]
    public async Task SinEmpleados_NoConsultaNiGuarda()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1)),
        }, out var handler, out var repo);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Empty(resultado);
        Assert.Equal(0, handler.Contar("/vacations_available"));
        repo.Verify(r => r.GuardarSaldos(It.IsAny<List<SaldoVacacionesDTO>>()), Times.Never);
    }

    [Fact]
    public async Task EmpleadoSinId_NoSeConsultaNiApareceEnLaLista()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 1, null, 2)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 1)),
            [RutaVacaciones(2)] = Ok(Vacaciones(2, 2)),
        }, out var handler, out _);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Equal(new long[] { 1, 2 }, resultado.Select(s => s.id));
        Assert.Equal(2, handler.Contar("/vacations_available"));
    }

    [Fact]
    public async Task VeinteEmpleados_NoPasaDeCincoPeticionesSimultaneas()
    {
        var ids = Enumerable.Range(1, 20).Select(i => (long?)i).ToArray();
        var servicio = CrearServicio(
            request =>
            {
                var ruta = request.RequestUri!.PathAndQuery;
                if (ruta.Contains(PrimeraPagina))
                {
                    return Ok(Empleados(1, ids));
                }
                var id = long.Parse(ruta.Split('/')[^2]);
                return Ok(Vacaciones(id, id));
            },
            out var handler, out _);

        var resultado = await servicio.ObtenerSaldos();

        Assert.Equal(20, resultado.Count);
        Assert.Equal(20, handler.Contar("/vacations_available"));
        Assert.InRange(handler.MaximoSimultaneas, 1, SaldoVacacionesService.MaximoConsultasSimultaneas);
    }

    [Fact]
    public async Task SinRepositorio_DevuelveLaLista()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 1)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 7)),
        }, out _, out _, conRepositorio: false);

        var resultado = await servicio.ObtenerSaldos();

        var saldo = Assert.Single(resultado);
        Assert.Equal(7m, saldo.stock);
    }

    [Fact]
    public async Task RepositorioLanzaExcepcion_SePropaga()
    {
        var servicio = CrearServicio(new Dictionary<string, (HttpStatusCode, string)>
        {
            [PrimeraPagina] = Ok(Empleados(1, 1)),
            [RutaVacaciones(1)] = Ok(Vacaciones(1, 7)),
        }, out _, out var repo);
        repo.Setup(r => r.GuardarSaldos(It.IsAny<List<SaldoVacacionesDTO>>()))
            .ThrowsAsync(new InvalidOperationException("Error de SQL simulado"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => servicio.ObtenerSaldos());
    }
}
