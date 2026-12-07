using apiBukLitoprocess.models;
using apiBukLitoprocess.repository.interfaces;

namespace apiBukLitoprocess.services.acciones;

public class AccionCambioJornada(IHistorialRepository historialRepository)
    : AccionCambioHistorialBase(historialRepository)
{
    public override CampoColaborador Campo => CampoColaborador.Jornada;
    protected override string Motivo => "Cambio en jornada";
}
