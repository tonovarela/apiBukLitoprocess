using apiBukLitoprocess.models;
using apiBukLitoprocess.repository.interfaces;

namespace apiBukLitoprocess.services.acciones;

public class AccionCambioSueldoDiario(IHistorialRepository historialRepository)
    : AccionCambioHistorialBase(historialRepository)
{
    public override CampoColaborador Campo => CampoColaborador.SueldoDiario;
    protected override string Motivo => "Aumento Sueldo";
}
