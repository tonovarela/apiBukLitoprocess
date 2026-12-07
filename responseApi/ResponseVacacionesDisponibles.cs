namespace apiBukLitoprocess.responseApi;

using System.Text.Json.Serialization;
using apiBukLitoprocess.helpers;

/// <summary>
/// Respuesta de Buk para GET employees/{id}/vacations_available.
/// Solo se declaran los campos que se usan; los datos del empleado que Buk repite
/// en la respuesta (full_name, civil_status, current_job…) no se deserializan.
/// </summary>
public class ResponseVacacionesDisponibles
{
    [JsonPropertyName("employee_id")]
    [JsonConverter(typeof(FlexibleLongConverter))]
    public long employee_id { get; set; }

    [JsonPropertyName("vacations")]
    public List<VacacionDisponibleRest>? vacations { get; set; }
}

public class VacacionDisponibleRest
{
    [JsonPropertyName("name")]
    public string? name { get; set; }

    [JsonPropertyName("stock")]
    public decimal? stock { get; set; }
}
