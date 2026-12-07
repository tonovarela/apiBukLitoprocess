using System;
using System.Globalization;
using apiBukLitoprocess.dtos;
using apiBukLitoprocess.responseApi;

namespace apiBukLitoprocess.mappers;

public static class ColaboradorExtensions
{
    static Dictionary<string, string> equivalenciasBancos = new Dictionary<string, string>
    {
        { "BBVA Bancomer", "BANCOMER" },
        { "Citibanamex", "BANAMEX" },
        { "Banco Azteca", "BANCO AZTECA" },
        { "Scotiabank", "SCOTIABANK" },
        { "Santander", "SANTANDER" },
    };

        static Dictionary<string, string> equivalenciasContratos = new Dictionary<string, string>
    {
        { "Sindicalizados1", "SINDICATO INDUSTRIAL" },
        { "Sindicalizados2", "SINDICATO INDUSTRIAL" }
    };

    // Concepto de baja: Buk (termination_reason) -> Lito (dbo.Personal.ConceptoBaja).
    // El webservice manda el código del select baja_operation_mexico_razon (p. ej. "renuncia_voluntaria");
    // también se aceptan los textos que muestra Buk por si algún endpoint los envía.
    static readonly Dictionary<string, string> equivalenciasConceptoBaja = new(StringComparer.OrdinalIgnoreCase)
    {
        // Códigos de Buk
        { "abandono_empleo", "Abandono de Empleo" },
        { "ausentismo", "Ausentismo" },
        { "muerte", "Defuncion" },
        { "jubilacion", "Pension" },
        { "renuncia_voluntaria", "Separ. Voluntaria" },
        { "terminacion_natural", "Termino de Contrato" },

        // Textos de Buk
        { "Abandono de empleo", "Abandono de Empleo" },
        { "Jubilación", "Pension" },
        { "Renuncia voluntaria", "Separ. Voluntaria" },
        { "Terminación natural del contrato por obra o tiempo determinado", "Termino de Contrato" },
    };

    public const string ConceptoBajaPorDefecto = "Problemas Familiares";

    /// <summary>
    /// Convierte el concepto de baja de Buk al concepto de Lito.
    /// Null o vacío devuelve "" (colaborador activo); un concepto no mapeado devuelve "Problemas Familiares".
    /// </summary>
    public static string MapearConceptoBaja(string? conceptoBuk)
    {
        if (string.IsNullOrWhiteSpace(conceptoBuk))
            return string.Empty;

        return equivalenciasConceptoBaja.TryGetValue(conceptoBuk.Trim(), out var conceptoLito)
            ? conceptoLito
            : ConceptoBajaPorDefecto;
    }

     public static ColaboradorDTO ToColaboradorDTO(this ColaboradorResponse colaborador)
    {        
        string banco = colaborador.bank != null ? (equivalenciasBancos.TryGetValue(colaborador.bank, out var bancoEquivalente) ? bancoEquivalente : colaborador.bank) : String.Empty;
        Console.WriteLine($"Banco original: {colaborador.bank}, Banco mapeado: {banco}");
        string centroCostos = colaborador.custom_attributes?.centroCostos?.Split('|')[0] ?? String.Empty;
         return new ColaboradorDTO
        {
            id = colaborador.id,
            Estatus = colaborador.status ?? String.Empty,
            Nombre = colaborador.first_name?.ToUpper() ?? string.Empty,
            ApellidoPaterno = colaborador.surname?.ToUpper() ?? string.Empty,
            ApellidoMaterno = colaborador.second_surname?.ToUpper() ?? string.Empty,
            
            CURP = colaborador.curp ?? string.Empty,
            RFC = colaborador.rfc ?? string.Empty,
            Correo_Corporativo = colaborador.email ?? string.Empty,
            Correo_Personal = colaborador.personal_email ?? string.Empty,

            NSS = colaborador.social_security ?? string.Empty,
            Direccion = colaborador.address ?? string.Empty,
            CodigoPostal = colaborador.postal_code ?? String.Empty,
            
            Telefono = colaborador.phone ?? String.Empty,
            FechaNacimiento = colaborador.birthday?.ToString("yyyy-dd-MM") ?? "1990-01-01",
            
            Sexo = colaborador.gender == "M" ? "Masculino" : "Femenino",
            Ext  =colaborador.custom_attributes?.Ext ?? String.Empty,            

            IdColaborador = colaborador.custom_attributes?.idColaborador?.Trim() ?? "0",
            TipoColaborador = colaborador.custom_attributes?.tipoColaborador ?? String.Empty,
            Alergias = colaborador.custom_attributes?.Alergias ?? String.Empty,
            NumInt = colaborador.custom_attributes?.numInt ?? String.Empty,
            NumExt = colaborador.custom_attributes?.numExt ?? String.Empty,
            
            CentroCostos = centroCostos,

            // Datos de contacto de emergencia
            Beneficiario1 = colaborador.custom_attributes?.Beneficiario1 ?? String.Empty,
            Beneficiario2 = colaborador.custom_attributes?.Beneficiario2 ?? String.Empty,
            Beneficiario3 = colaborador.custom_attributes?.Beneficiario3 ?? String.Empty,

            ParentescoBeneficiario1 = colaborador.custom_attributes?.parentescoBeneficiario1 ?? String.Empty,
            ParentescoBeneficiario2 = colaborador.custom_attributes?.parentescoBeneficiario2 ?? String.Empty,
            ParentescoBeneficiario3 = colaborador.custom_attributes?.parentescoBeneficiario3 ?? String.Empty,

            FechaNacimientoBeneficiario1 = colaborador.custom_attributes?.fecNacBeneficiario1 ?? String.Empty,
            FechaNacimientoBeneficiario2 = colaborador.custom_attributes?.fecNacBeneficiario2 ?? String.Empty,
            FechaNacimientoBeneficiario3 = colaborador.custom_attributes?.fecNacBeneficiario3 ?? String.Empty,

            PorcentajeBeneficiario1 = colaborador.custom_attributes?.porcBeneficiario1,
            PorcentajeBeneficiario2 = colaborador.custom_attributes?.porcBeneficiario2,
            PorcentajeBeneficiario3 = colaborador.custom_attributes?.porcBeneficiario3,
            

            ContactoEmergencia1 = colaborador.custom_attributes?.contactoEmergencia1 ?? String.Empty,
            ContactoEmergencia2 = colaborador.custom_attributes?.contactoEmergencia2 ?? String.Empty,
            ParentescoContactoEmerg1 = colaborador.custom_attributes?.parentestoContactoEmerg1 ?? String.Empty,
            ParentescoContactoEmerg2 = colaborador.custom_attributes?.parentestoContactoEmerg2 ?? String.Empty,

            TelContactoEmerg1 = colaborador.custom_attributes?.telContactoEmerg1 ?? String.Empty,
            TelContactoEmerg2 = colaborador.custom_attributes?.telContactoEmerg2 ?? String.Empty,
            TipoSangre = colaborador.custom_attributes?.tipoSangre ?? String.Empty,             
            EstadoCivil = colaborador.custom_attributes?.EstadoCivil ?? String.Empty,
            
            NivelAcademico = colaborador.custom_attributes?.NivelAcademico ?? String.Empty,
            Colonia = colaborador.custom_attributes?.Colonia ?? String.Empty,
            Delegacion = colaborador.custom_attributes?.Delegacion ?? String.Empty,
            Poblacion = colaborador.custom_attributes?.Delegacion ?? String.Empty,

            BossId= colaborador.current_job?.boss?.id ?? 0,
            Puesto = colaborador.current_job?.role?.name?.ToUpperInvariant() ?? String.Empty,

            ConceptoBaja = MapearConceptoBaja(colaborador.termination_reason),

            FechaAlta = colaborador.active_since ,
            FechaBaja = colaborador.active_until == null ? null : colaborador.active_until.Value.ToString("yyyy-MM-dd"),
            SalarioDiario = (colaborador.current_job?.wage  ?? 0) / 30,
            Estado = colaborador.custom_attributes?.lugarNacimiento ?? String.Empty,
            Banco = banco,
            PersonalCuenta = colaborador.account_number ?? String.Empty,
            NumeroHijos = colaborador.custom_attributes?.NumeroHijos ?? String.Empty,
            Sindicato = colaborador.custom_attributes?.TipoContrato != null ? (equivalenciasContratos.TryGetValue(colaborador.custom_attributes.TipoContrato, out var contratoEquivalente) ? contratoEquivalente : "Confianza") : String.Empty,
            TipoContrato=colaborador.current_job?.worker_kind ?? String.Empty,
            PeriodoTipo = colaborador.period_type != null ? (colaborador.period_type == "weekly" ? "Semanal" : "Quincenal") : String.Empty,
            FactorJornada = colaborador.custom_attributes?.FactorJornada ?? String.Empty,
            Categoria = colaborador.custom_attributes?.TipoContrato ?? String.Empty,
            RFCBoss=colaborador.current_job?.boss?.rfc ?? String.Empty,

            Id_Vacante = colaborador.custom_attributes?.Solicitud ?? String.Empty,            
            
            LugarNacimiento = colaborador.custom_attributes?.lugarNacimiento ?? String.Empty,
            FechaAntiguedad=colaborador.active_since,
            esBecario = colaborador.current_job?.role?.name?.ToLower().Contains("becario") ?? false,
        


        };
    }

    // Convierte Id_Vacante (#Solicitud de Buk) a int. Solo acepta enteros positivos sin signo ni
    // decimales; vacío, no numérico, 0 o un valor que desborda int devuelven null.
    public static int? ObtenerIdVacante(this ColaboradorDTO colaborador)
    {
        var valor = colaborador.Id_Vacante?.Trim();
        if (string.IsNullOrEmpty(valor))
            return null;

        return int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var idVacante) && idVacante > 0
            ? idVacante
            : null;
    }

}
