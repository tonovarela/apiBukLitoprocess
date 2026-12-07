using apiBukLitoprocess.models;
using apiBukLitoprocess.repository.interfaces;

namespace apiBukLitoprocess.services.acciones;

public class AccionCambioPuesto(IHistorialRepository historialRepository)
    : AccionCambioHistorialBase(historialRepository)
{
    public override CampoColaborador Campo => CampoColaborador.Puesto;
    protected override string Motivo => "Cambio de puesto";
}
