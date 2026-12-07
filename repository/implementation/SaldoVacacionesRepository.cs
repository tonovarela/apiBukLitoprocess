using System.Data;
using apiBukLitoprocess.data;
using apiBukLitoprocess.dtos;
using apiBukLitoprocess.repository.interfaces;
using Microsoft.Data.SqlClient;

namespace apiBukLitoprocess.repository.implementation;

public class SaldoVacacionesRepository : ISaldoVacacionesRepository
{
    private readonly DbConnectionFactory _dbConnectionFactory;
    private readonly ILogger<SaldoVacacionesRepository> _logger;

    public SaldoVacacionesRepository(DbConnectionFactory dbConnectionFactory, ILogger<SaldoVacacionesRepository> logger)
    {
        _dbConnectionFactory = dbConnectionFactory;
        _logger = logger;
    }

    // El rollback solo aplica si la transaccion sigue viva: si fallo el propio Commit o se
    // cayo la conexion, tx queda zombie y Rollback() lanzaria una excepcion desde dentro del
    // catch, ocultando el error original.
    private void RevertirTransaccion(SqlTransaction tx)
    {
        try
        {
            if (tx.Connection is not null)
            {
                tx.Rollback();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo revertir la transaccion");
        }
    }

    /// <summary>
    /// Reemplaza la foto completa de Buk.dbo.SaldoVacaciones en una sola transaccion (todo o nada).
    /// TABLOCKX en el DELETE bloquea la tabla hasta el Commit para que dos llamadas simultaneas
    /// no dejen filas de las dos (la tabla no tiene PK). Con la lista vacia no toca la tabla.
    /// </summary>
    public async Task GuardarSaldos(List<SaldoVacacionesDTO> saldos)
    {
        if (saldos.Count == 0)
        {
            return;
        }

        using var connection = (SqlConnection)_dbConnectionFactory.CreateConnection();
        using var tx = connection.BeginTransaction();

        const string sqlBorrar = "DELETE FROM Buk.dbo.SaldoVacaciones WITH (TABLOCKX);";

        const string sqlInsertar = @"
        INSERT INTO Buk.dbo.SaldoVacaciones
            (id_colaborador, rfc, num_empleado, stock, stock_legales, stock_lito, stock_lito_c1)
        VALUES
            (@IdColaborador, @Rfc, @NumEmpleado, @Stock, @StockLegales, @StockLito, @StockLitoC1);";

        try
        {
            int borradas;
            using (var borrar = new SqlCommand(sqlBorrar, connection, tx))
            {
                borradas = await borrar.ExecuteNonQueryAsync();
            }

            using var cmd = new SqlCommand(sqlInsertar, connection, tx);
            cmd.Parameters.Add("@IdColaborador", SqlDbType.Int);
            cmd.Parameters.Add("@Rfc", SqlDbType.VarChar, 14);
            cmd.Parameters.Add("@NumEmpleado", SqlDbType.VarChar, 50);
            AgregarDecimal(cmd, "@Stock");
            AgregarDecimal(cmd, "@StockLegales");
            AgregarDecimal(cmd, "@StockLito");
            AgregarDecimal(cmd, "@StockLitoC1");

            foreach (var s in saldos)
            {
                cmd.Parameters["@IdColaborador"].Value = checked((int)s.id);
                cmd.Parameters["@Rfc"].Value = s.rfc;
                cmd.Parameters["@NumEmpleado"].Value = s.idColaborador;
                cmd.Parameters["@Stock"].Value = (object?)s.stock ?? DBNull.Value;
                cmd.Parameters["@StockLegales"].Value = (object?)s.stock_legales ?? DBNull.Value;
                cmd.Parameters["@StockLito"].Value = (object?)s.stock_vacaciones_litoprocess ?? DBNull.Value;
                cmd.Parameters["@StockLitoC1"].Value = (object?)s.stock_vacaciones_litoprocess_c1 ?? DBNull.Value;

                await cmd.ExecuteNonQueryAsync();
            }

            tx.Commit();
            _logger.LogInformation("SaldoVacaciones: {Insertadas} insertadas, {Borradas} borradas", saldos.Count, borradas);
        }
        catch
        {
            RevertirTransaccion(tx);
            throw;
        }
    }

    private static void AgregarDecimal(SqlCommand cmd, string nombre)
    {
        var parametro = cmd.Parameters.Add(nombre, SqlDbType.Decimal);
        parametro.Precision = 6;
        parametro.Scale = 2;
    }
}
