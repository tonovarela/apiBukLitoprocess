using apiBukLitoprocess.models;
using apiBukLitoprocess.repository.interfaces;

namespace apiBukLitoprocess.services.acciones;

public class AccionCambioReportaA(IHistorialRepository historialRepository)
    : AccionCambioHistorialBase(historialRepository)
{
    public override CampoColaborador Campo => CampoColaborador.ReportaA;
    protected override string Motivo => "Cambio de jefe";
}
