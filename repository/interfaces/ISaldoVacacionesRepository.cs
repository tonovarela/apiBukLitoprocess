using apiBukLitoprocess.DTOs;

namespace apiBukLitoprocess.repository.interfaces;

public interface ISaldoVacacionesRepository
{
    /// <summary>
    /// Reemplaza la foto actual de saldos de vacaciones (una fila por id de Buk) en una
    /// transacción de todo o nada: los empleados que no vienen en la lista dejan de estar
    /// en la tabla. Con la lista vacía no toca la tabla. Los stock null se guardan como NULL
    /// y "" como ''. Ante cualquier error hace rollback y relanza la excepción.
    /// </summary>
    Task GuardarSaldos(List<SaldoVacacionesDTO> saldos);
}
