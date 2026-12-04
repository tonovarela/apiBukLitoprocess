using System.Text.Json;
using apiBukLitoprocess.mappers;
using apiBukLitoprocess.responseApi;
using Xunit;

namespace apiBukLitoprocess.Tests;

/// <summary>
/// Pruebas del mapper ColaboradorResponse + vacations → SaldoVacacionesDTO (SPEC 05).
/// Todos los datos son sintéticos.
/// </summary>
public class SaldoVacacionesExtensionsTests
{
    private static readonly JsonSerializerOptions Opciones = new() { PropertyNameCaseInsensitive = true };

    private static ColaboradorResponse Empleado(
        long? id = 9001,
        string? fullName = "Nombre Sintetico Prueba",
        string? rfc = "XAXX010101000",
        string? idColaborador = "1001")
    {
        var idJson = id is null ? "null" : id.Value.ToString();
        var customJson = idColaborador is null
            ? "{}"
            : $$"""{ "idColaborador": {{JsonSerializer.Serialize(idColaborador)}} }""";

        return JsonSerializer.Deserialize<ColaboradorResponse>($$"""
        {
          "id": {{idJson}},
          "full_name": {{JsonSerializer.Serialize(fullName)}},
          "rfc": {{JsonSerializer.Serialize(rfc)}},
          "custom_attributes": {{customJson}}
        }
        """, Opciones)!;
    }

    /// <summary>Deserializa el arreglo vacations tal como llega de Buk.</summary>
    private static List<VacacionDisponibleRest> Vacaciones(string jsonArray) =>
        JsonSerializer.Deserialize<ResponseVacacionesDisponibles>(
            $$"""{ "employee_id": 9001, "vacations": {{jsonArray}} }""", Opciones)!.vacations!;

    // ---- Tabla de ejemplos de la spec ----

    [Fact]
    public void SoloC1_Entero()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones("""[{"name":"vacaciones_litoprocess_c1","stock":19}]"""));

        Assert.Equal(19m, dto.stock);
        Assert.Equal(19m, dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void SoloC1_Negativo()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones("""[{"name":"vacaciones_litoprocess_c1","stock":-0.9}]"""));

        Assert.Equal(-0.9m, dto.stock);
        Assert.Equal(-0.9m, dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void C1MasLitoprocess_Suma()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones(
            """[{"name":"vacaciones_litoprocess_c1","stock":25.0},{"name":"vacaciones_litoprocess","stock":-1.0}]"""));

        Assert.Equal(24.0m, dto.stock);
        Assert.Equal(25.0m, dto.stock_vacaciones_litoprocess_c1);
        Assert.Equal(-1.0m, dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void C1MasLegales_Suma()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones(
            """[{"name":"vacaciones_litoprocess_c1","stock":0},{"name":"legales","stock":0.2}]"""));

        Assert.Equal(0.2m, dto.stock);
        Assert.Equal(0m, dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Equal(0.2m, dto.stock_legales);
    }

    [Fact]
    public void ListaVacia_TodosNull()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones("[]"));

        Assert.Null(dto.stock);
        Assert.Null(dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void ListaNull_TodosNull()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(null);

        Assert.Null(dto.stock);
        Assert.Null(dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void TipoDesconocido_SumaAStockYSeReporta()
    {
        var vacaciones = Vacaciones(
            """[{"name":"vacaciones_litoprocess_c1","stock":10},{"name":"otro_tipo","stock":3}]""");

        var dto = Empleado().ToSaldoVacacionesDTO(vacaciones);

        Assert.Equal(13m, dto.stock);
        Assert.Equal(10m, dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
        Assert.Equal(new[] { "otro_tipo" }, SaldoVacacionesExtensions.TiposDesconocidos(vacaciones));
    }

    [Fact]
    public void C1ConStockNull_TodosNull()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones("""[{"name":"vacaciones_litoprocess_c1","stock":null}]"""));

        Assert.Null(dto.stock);
        Assert.Null(dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Null(dto.stock_legales);
    }

    [Fact]
    public void C1NullMasLegales_SumaSoloLosQueTraenValor()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones(
            """[{"name":"vacaciones_litoprocess_c1","stock":null},{"name":"legales","stock":2}]"""));

        Assert.Equal(2m, dto.stock);
        Assert.Null(dto.stock_vacaciones_litoprocess_c1);
        Assert.Null(dto.stock_vacaciones_litoprocess);
        Assert.Equal(2m, dto.stock_legales);
    }

    // ---- Casos adicionales ----

    [Fact]
    public void TiposConocidos_NoSonDesconocidos()
    {
        var vacaciones = Vacaciones(
            """[{"name":"vacaciones_litoprocess_c1","stock":1},{"name":"vacaciones_litoprocess","stock":1},{"name":"legales","stock":1}]""");

        Assert.Empty(SaldoVacacionesExtensions.TiposDesconocidos(vacaciones));
        Assert.Empty(SaldoVacacionesExtensions.TiposDesconocidos(null));
    }

    [Fact]
    public void TipoRepetido_SeSumaEnSuColumna()
    {
        var dto = Empleado().ToSaldoVacacionesDTO(Vacaciones(
            """[{"name":"legales","stock":1.5},{"name":"legales","stock":2}]"""));

        Assert.Equal(3.5m, dto.stock);
        Assert.Equal(3.5m, dto.stock_legales);
    }

    [Fact]
    public void FullNameYRfc_ConEspacios_SeRecortan()
    {
        var dto = Empleado(fullName: "  Nombre Sintetico  ", rfc: " XAXX010101000 ").ToSaldoVacacionesDTO(null);

        Assert.Equal("Nombre Sintetico", dto.full_name);
        Assert.Equal("XAXX010101000", dto.rfc);
    }

    [Fact]
    public void Rfc_EnMinusculas_SeConvierteAMayusculas()
    {
        var dto = Empleado(rfc: " xaxx010101000 ").ToSaldoVacacionesDTO(null);

        Assert.Equal("XAXX010101000", dto.rfc);
    }

    [Fact]
    public void FullNameYRfcNull_CadenaVacia()
    {
        var dto = Empleado(fullName: null, rfc: null).ToSaldoVacacionesDTO(null);

        Assert.Equal("", dto.full_name);
        Assert.Equal("", dto.rfc);
    }

    [Fact]
    public void IdColaborador_SeRecorta()
    {
        var dto = Empleado(idColaborador: " 1001 ").ToSaldoVacacionesDTO(null);

        Assert.Equal("1001", dto.idColaborador);
    }

    [Fact]
    public void IdColaboradorNull_Cero()
    {
        var dto = Empleado(idColaborador: null).ToSaldoVacacionesDTO(null);

        Assert.Equal("0", dto.idColaborador);
    }

    [Fact]
    public void Id_TalCual()
    {
        var dto = Empleado(id: 4242).ToSaldoVacacionesDTO(null);

        Assert.Equal(4242, dto.id);
    }

    [Fact]
    public void NombreEnMayusculas_CaeEnSuColumna()
    {
        var vacaciones = Vacaciones("""[{"name":"LEGALES","stock":5}]""");

        var dto = Empleado().ToSaldoVacacionesDTO(vacaciones);

        Assert.Equal(5m, dto.stock_legales);
        Assert.Equal(5m, dto.stock);
        Assert.Empty(SaldoVacacionesExtensions.TiposDesconocidos(vacaciones));
    }

    [Fact]
    public void EmpleadoSinId_LanzaArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Empleado(id: null).ToSaldoVacacionesDTO(null));
    }
}
