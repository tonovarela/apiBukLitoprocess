using System;
using apiBukLitoprocess.dtos;

namespace apiBukLitoprocess.repository.interfaces;

public interface IAsistenciaRepository
{

  public Task EliminarJornadaDesdeFecha(DateOnly fecha);

  public Task InsertarLoteChecadasIgnorandoDuplicados(List<ChecadaDTO> checadaDTOs);

  public Task InsertarJornadasIgnorandoDuplicados(List<JornadaDTO> jornadas);
    

  // public Task InsertarAsistenciasIgnorandoDuplicados(List<AsistenciaDTO> asistencias);

}
