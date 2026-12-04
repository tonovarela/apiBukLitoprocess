using apiBukLitoprocess.DTOs;
using apiBukLitoprocess.responseApi;

namespace apiBukLitoprocess.mappers;

/// <summary>Nombres de los tipos de vacación de Buk que tienen columna propia en SaldoVacacionesDTO.</summary>
public static class TiposVacacion
{
    public const string LitoprocessC1 = "vacaciones_litoprocess_c1";
    public const string Litoprocess   = "vacaciones_litoprocess";
    public const string Legales       = "legales";

    internal static readonly HashSet<string> Conocidos = new(StringComparer.OrdinalIgnoreCase)
    {
        LitoprocessC1,
        Litoprocess,
        Legales
    };
}

public static class SaldoVacacionesExtensions
{
    /// <summary>
    /// Arma el SaldoVacacionesDTO de un empleado de employees/active con los tipos de
    /// vacations_available. stock suma los stock no nulos de todos los tipos (incluidos los
    /// desconocidos); si ninguno trae valor, queda null. Cada columna por tipo suma los stock
    /// de ese tipo y queda null si el tipo no viene o todos sus stock son null.
    /// </summary>
    /// <exception cref="ArgumentException">Si el empleado no trae id.</exception>
    public static SaldoVacacionesDTO ToSaldoVacacionesDTO(
        this ColaboradorResponse empleado,
        IReadOnlyCollection<VacacionDisponibleRest>? vacaciones)
    {
        if (!empleado.id.HasValue)
        {
            throw new ArgumentException("El empleado no trae id.", nameof(empleado));
        }

        var lista = vacaciones ?? Array.Empty<VacacionDisponibleRest>();

        return new SaldoVacacionesDTO
        {
            id = empleado.id.Value,
            full_name = empleado.full_name?.Trim() ?? "",
            rfc = empleado.rfc?.Trim().ToUpperInvariant() ?? "",
            idColaborador = empleado.custom_attributes?.idColaborador?.Trim() ?? "0",
            stock = SumarStock(lista),
            stock_vacaciones_litoprocess_c1 = SumarStock(lista.Where(v => EsTipo(v, TiposVacacion.LitoprocessC1))),
            stock_vacaciones_litoprocess = SumarStock(lista.Where(v => EsTipo(v, TiposVacacion.Litoprocess))),
            stock_legales = SumarStock(lista.Where(v => EsTipo(v, TiposVacacion.Legales)))
        };
    }

    /// <summary>Nombres de los tipos que no están en TiposVacacion (sin repetir).</summary>
    public static IEnumerable<string> TiposDesconocidos(
        IReadOnlyCollection<VacacionDisponibleRest>? vacaciones)
    {
        if (vacaciones is null)
        {
            return Enumerable.Empty<string>();
        }

        return vacaciones
            .Select(v => v.name ?? "")
            .Where(nombre => !TiposVacacion.Conocidos.Contains(nombre))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool EsTipo(VacacionDisponibleRest vacacion, string tipo) =>
        string.Equals(vacacion.name, tipo, StringComparison.OrdinalIgnoreCase);

    private static decimal? SumarStock(IEnumerable<VacacionDisponibleRest> vacaciones)
    {
        var valores = vacaciones
            .Where(v => v.stock.HasValue)
            .Select(v => v.stock!.Value)
            .ToList();

        return valores.Count == 0 ? null : valores.Sum();
    }
}
