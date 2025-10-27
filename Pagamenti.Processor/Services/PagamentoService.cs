using Dapper;
using Microsoft.Data.SqlClient;
using Ordini.Contracts.Events;
using System;

namespace Pagamenti.Processor.Services
{
    public class PagamentoService
    {
        private readonly string _connectionString;
        private readonly ILogger<PagamentoService> _logger;

        public PagamentoService(
            IConfiguration configuration, ILogger<PagamentoService> logger)
        {
            _connectionString = configuration.GetConnectionString("MainDbConString")!;
            _logger = logger;
        }

        /// <summary>
        /// Simula l'elaborazione di un pagamento.
        /// </summary>
        public async Task<(bool Successo, string Motivo)> ProvaAdEseguirePagamento(InventarioRiservatoEvent evento)
        {
            // La logica di simulazione rimane la stessa
            if (evento.CodiceCliente.Equals("cliente-fallito", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Pagamento fallito deliberatamente per il cliente di test: {CodiceCliente}", evento.CodiceCliente);
               
                await SalvaTransazione(evento, "FALLITO");
                
                return (false, "Credito insufficiente per il cliente (simulato).");
            }

            _logger.LogInformation("Pagamento approvato per il cliente: {CodiceCliente}", evento.CodiceCliente);
           
            await SalvaTransazione(evento, "RIUSCITO");
            
            return (true, "Pagamento approvato.");
        }

        private async Task SalvaTransazione(InventarioRiservatoEvent evento, string stato)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    INSERT INTO Pagamenti (Id, OrdineId, CodiceCliente, Importo, Stato, DataTransazione)
                    VALUES (@Id, @OrdineId, @CodiceCliente, @Importo, @Stato, @DataTransazione)";

                await connection.ExecuteAsync(sql, new
                {
                    Id = Guid.NewGuid(),
                    evento.OrdineId,
                    evento.CodiceCliente,
                    Importo = evento.ImportoTotale,
                    Stato = stato,
                    DataTransazione = DateTime.UtcNow
                });

                _logger.LogInformation("Transazione di pagamento per OrdineId {OrdineId} salvata con stato: {Stato}", 
                    evento.OrdineId, stato);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errore durante il salvataggio della transazione di pagamento per OrdineId {OrdineId}", 
                    evento.OrdineId);
                throw;
            }
        }
    }
}
