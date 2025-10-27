using Dapper;
using Microsoft.Data.SqlClient;
using Ordini.Contracts.Models;

namespace Ordini.Api.Services
{
    public class OrdineService
    {
        private readonly string _connectionString;

        public OrdineService(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("MainDbConString")!;
        }

        // Recupera un ordine per ID, includendo i dettagli associati.
        public async Task<Ordine?> GetOrdineByIdAsync(string id)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            // SQL aggiornato per usare il parametro Guid
            var sql = @"SELECT * FROM ORDINI WHERE Id = @id";
            var ordine = await connection.QuerySingleOrDefaultAsync<Ordine>(sql, new { id });

            if (ordine != null)
            {
                var sqlDettaglio = @"SELECT * FROM DETTORDINI WHERE IdOrdine = @idOrdine";
                var dettagli = await connection.QueryAsync<DettaglioOrdine>(sqlDettaglio, new { idOrdine = id });
                ordine.Dettagli = dettagli.ToList();
            }
            else
            {
                throw new DirectoryNotFoundException($"L'ordine con ID {id} non è stato trovato.");
                //return null; // Restituisce null se l'ordine non viene trovato
            }

            return ordine;
        }
    }
}
