using apiBukLitoprocess.models;
using apiBukLitoprocess.repository.interfaces;

namespace apiBukLitoprocess.services.acciones;

public class AccionCambioCentroCostos(IHistorialRepository historialRepository)
    : AccionCambioHistorialBase(historialRepository)
{
    public override CampoColaborador Campo => CampoColaborador.CentroCostos;
    protected override string Motivo => "Cambio de Centro de costos";
}
