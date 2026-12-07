namespace apiBukLitoprocess.dtos;

/// <summary>
/// Saldo de vacaciones de un empleado activo de Buk.
/// stock es la suma de todos los tipos; cada stock_* es el saldo de un tipo conocido.
/// Un null significa que el empleado no trae ese tipo (no es lo mismo que saldo cero).
/// </summary>
public class SaldoVacacionesDTO
{
    public required long id { get; set; }
    public required string full_name { get; set; }
    public required string rfc { get; set; }
    public required string idColaborador { get; set; }
    public decimal? stock { get; set; }
    public decimal? stock_vacaciones_litoprocess_c1 { get; set; }
    public decimal? stock_vacaciones_litoprocess { get; set; }
    public decimal? stock_legales { get; set; }
}
