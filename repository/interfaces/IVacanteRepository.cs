using apiBukLitoprocess.DTOs;

namespace apiBukLitoprocess.repository.interfaces;

public interface IVacanteRepository
{
    /// <summary>
    /// Upsert por id_vacante en Buk.dbo.Vacante: inserta las nuevas, actualiza
    /// puesto, estado y fecha_registro de las existentes y no borra las que no vienen.
    /// </summary>
    Task GuardarVacantes(List<VacanteDTO> vacantes);

    /// <summary>
    /// Upsert por id_colaborador en Buk.dbo.PersonalVacante: si el colaborador ya tiene fila,
    /// actualiza id_vacante y personal; si no, inserta. Siempre deja una sola fila por colaborador.
    /// Devuelve si la fila se insertó o se actualizó.
    /// </summary>
    Task<ResultadoPersonalVacante> GuardarPersonalVacante(int idVacante, string personal, int idColaborador);
}
