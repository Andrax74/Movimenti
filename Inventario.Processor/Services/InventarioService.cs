using Dapper;
using Microsoft.Data.SqlClient;
using Ordini.Contracts.Events;


namespace Inventario.Processor.Services
{
    public class InventarioService
    {
        private readonly string _connectionString;
        private readonly ILogger<InventarioService> _logger;

        public InventarioService(
                IConfiguration configuration, ILogger<InventarioService> logger)
        {
            _connectionString = configuration.GetConnectionString("MainDbConString")!;
            _logger = logger;
        }

        /// <summary>
        /// Tenta di aggiornare le scorte in base ai dati di un OrdineCreatoEvent.
        /// </summary
        public async Task<(bool Successo, string? Errore)> ProvaAdAggiornareScorte(OrdineCreatoEvent evento)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = await connection.BeginTransactionAsync();

            try
            {

                foreach (var prodotto in evento.Dettagli)
                {
                    var sqlCheck = "SELECT QtaDisponibile FROM GIACENZE WHERE CodArt = @CodArt";
                    var qtaDisponibile = await connection.QuerySingleOrDefaultAsync<int?>(sqlCheck, new { prodotto.CodArt }, transaction);

                    if (qtaDisponibile is null || qtaDisponibile < prodotto.Qta)
                    {
                        await transaction.RollbackAsync();
                        return (false, $"Prodotto {prodotto.CodArt} non disponibile o esaurito.");
                    }

                    var sqlUpdate = "UPDATE GIACENZE SET QtaDisponibile = QtaDisponibile - @Qta WHERE CodArt = @CodArt";
                    await connection.ExecuteAsync(sqlUpdate, new { prodotto.Qta, prodotto.CodArt }, transaction);
                }

                await transaction.CommitAsync();
                return (true, null);

            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Errore durante l'aggiornamento scorte per OrdineId: {OrdineId}", evento.OrdineId);

                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Esegue l'azione compensativa per ripristinare le scorte.
        /// </summary>
        public async Task ProvaARipristinareScorte(string ordineId, IEnumerable<DettaglioProdotto> prodottiDaRipristinare)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                foreach (var prodotto in prodottiDaRipristinare)
                {
                    var sqlRestore = "UPDATE GIACENZE SET QtaDisponibile = QtaDisponibile + @Qta WHERE CodArt = @CodArt";
                    await connection.ExecuteAsync(sqlRestore, new { prodotto.Qta, prodotto.CodArt }, transaction);
                }

                await transaction.CommitAsync();
                _logger.LogWarning("AZIONE COMPENSATIVA ESEGUITA: Scorte ripristinate per OrdineId: {OrdineId}", ordineId);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogCritical(ex, "FALLIMENTO CRITICO AZIONE COMPENSATIVA per OrdineId: {OrdineId}.", ordineId);
                throw;
            }
        }
    }
}
