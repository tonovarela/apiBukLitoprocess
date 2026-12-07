using System.Net;
using apiBukLitoprocess.Clases;
using apiBukLitoprocess.conf;
using apiBukLitoprocess.DTOs;
using apiBukLitoprocess.mappers;
using apiBukLitoprocess.repository.interfaces;
using apiBukLitoprocess.responseApi;

namespace apiBukLitoprocess.Services;

/// <summary>
/// Obtiene de Buk el saldo de vacaciones de todos los empleados activos (SPEC 05).
/// </summary>
public class SaldoVacacionesService
{
    /// <summary>Máximo de peticiones simultáneas a employees/{id}/vacations_available.</summary>
    public const int MaximoConsultasSimultaneas = 5;

    private const string RutaEmpleadosActivos = "employees/active";

    private readonly RestClientService _restClient;
    private readonly ISaldoVacacionesRepository? _saldoVacacionesRepository;

    /// <param name="saldoVacacionesRepository">
    /// Opcional: mientras no exista la spec de persistencia no se registra en DI y llega null;
    /// en ese caso el servicio solo devuelve los datos.
    /// </param>
    public SaldoVacacionesService(
        RestClientService restClient,
        ISaldoVacacionesRepository? saldoVacacionesRepository = null)
    {
        _restClient = restClient;
        _saldoVacacionesRepository = saldoVacacionesRepository;
    }

    /// <summary>
    /// Descarga los empleados activos, consulta el saldo de cada uno (máximo
    /// <see cref="MaximoConsultasSimultaneas"/> a la vez), los mapea en el orden de Buk y,
    /// si hay repositorio y al menos un saldo, los guarda. Un 404 en vacations_available se
    /// toma como empleado sin saldos; cualquier otro error se propaga y no se guarda nada.
    /// </summary>
    public async Task<List<SaldoVacacionesDTO>> ObtenerSaldos()
    {
        var empleados = await _restClient.ObtenerPaginadoAsync<ResponseListColaborador, ColaboradorResponse, ColaboradorResponse>(
            ApiClientNames.Buk,
            page => page == 1
                ? $"{RutaEmpleadosActivos}?page_size=100"
                : $"{RutaEmpleadosActivos}?page={page}&page_size=100",
            response => response.data,
            response => response.pagination?.TotalPages ?? 1,
            empleado => empleado);

        var sinId = empleados.Count(e => !e.id.HasValue);
        if (sinId > 0)
        {
            EventLogger.Warning("Empleados activos omitidos sin id", new { total = sinId });
        }

        var conId = empleados.Where(e => e.id.HasValue).ToList();

        using var semaforo = new SemaphoreSlim(MaximoConsultasSimultaneas);
        var vacacionesPorEmpleado = await Task.WhenAll(
            conId.Select(e => ObtenerVacaciones(e.id!.Value, semaforo)));

        var saldos = new List<SaldoVacacionesDTO>(conId.Count);
        var empleadosPorTipoDesconocido = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < conId.Count; i++)
        {
            var vacaciones = vacacionesPorEmpleado[i];
            saldos.Add(conId[i].ToSaldoVacacionesDTO(vacaciones));

            foreach (var tipo in SaldoVacacionesExtensions.TiposDesconocidos(vacaciones))
            {
                empleadosPorTipoDesconocido[tipo] = empleadosPorTipoDesconocido.GetValueOrDefault(tipo) + 1;
            }
        }

        if (empleadosPorTipoDesconocido.Count > 0)
        {
            EventLogger.Warning("Tipos de vacación desconocidos", new
            {
                tipos = empleadosPorTipoDesconocido.Select(t => new { nombre = t.Key, empleados = t.Value }).ToList()
            });
        }

        if (saldos.Count > 0 && _saldoVacacionesRepository is not null)
        {
            await _saldoVacacionesRepository.GuardarSaldos(saldos);
        }

        return saldos;
    }

    private async Task<List<VacacionDisponibleRest>?> ObtenerVacaciones(long idEmpleado, SemaphoreSlim semaforo)
    {
        await semaforo.WaitAsync();
        try
        {
            var respuesta = await _restClient.GetAsync<ResponseVacacionesDisponibles>(
                ApiClientNames.Buk,
                $"employees/{idEmpleado}/vacations_available");
            return respuesta?.vacations;
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            EventLogger.Warning("Empleado sin saldos de vacaciones (404 en Buk)", new { id = idEmpleado });
            return null;
        }
        finally
        {
            semaforo.Release();
        }
    }
}
