using Dapper;
using Microsoft.Data.SqlClient;
using Ordini.Contracts.Events;
using Ordini.Contracts.Models;
using Ordini.Processor.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Ordini.Processor.Services
{
    public class OrdineService
    {
        private readonly string _connectionString;
        private readonly ILogger<OrdineService> _logger;

        public OrdineService(
                 IConfiguration configuration,
                 ILogger<OrdineService> logger)
        {
            _connectionString = configuration.GetConnectionString("MainDbConString")!;
            _logger = logger;
        }

        /// Metodo chiave per il Pattern Outbox.
        /// /// In una singola transazione, crea l'ordine nel DB e prepara il messaggio
        /// /// per l'evento nella tabella Outbox, senza pubblicarlo ancora.
        /// /// </summary>
        /// /// <param name="nuovoOrdine">I dati del nuovo ordine.</param>
        /// /// <returns>Una tupla contenente l'ID del nuovo ordine e il messaggio Outbox creato.</returns>
        public async Task<(string NuovoId, OutboxMessage MessaggioOutbox)> CreateOrderInOutboxTransactionAsync(Ordine nuovoOrdine)
        {
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                // 1. CREA L'ORDINE NEL DATABASE
                var nuovoOrdineId = nuovoOrdine.Id;

                var sqlOrdine = @"
                INSERT INTO ORDINI (Id, Data, NumProg, IdPdv, CodiceCliente, Note, Stato)
                VALUES (@Id, @Data, @NumProg, @IdPdv, @CodiceCliente, @Note, @Stato);";

                await connection.ExecuteAsync(sqlOrdine, nuovoOrdine, transaction);

                // Inserisce i dettagli
                if (nuovoOrdine.Dettagli != null && nuovoOrdine.Dettagli.Any())
                {
                    var sqlDettaglio = @"
                    INSERT INTO DETTORDINI (IdOrdine, CodArt, Qta, Prezzo)
                    VALUES (@IdOrdine, @CodArt, @Qta, @Prezzo);";

                    foreach (var dettaglio in nuovoOrdine.Dettagli)
                    {
                        dettaglio.IdOrdine = nuovoOrdineId.ToString();
                        await connection.ExecuteAsync(sqlDettaglio, dettaglio, transaction);
                    }
                }

                // 2. PREPARA L'EVENTO E IL MESSAGGIO PER L'OUTBOX
                // Crea l'evento OrdineCreatoEvent
                var eventoCreato = new OrdineCreatoEvent
                {
                    OrdineId = nuovoOrdineId,
                    CodiceCliente = nuovoOrdine.CodiceCliente!,
                    ImportoTotale = nuovoOrdine!.Dettagli!.Sum(d => d.Prezzo * (decimal)d.Qta),
                    Dettagli = nuovoOrdine!.Dettagli!
                        .Select(d => new DettaglioProdotto(d.CodArt!, (int)d.Qta, d.Prezzo))
                        .ToList()
                };

                // Crea il messaggio Outbox
                var outboxMessage = new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    OccurredOnUtc = DateTime.UtcNow,
                    Type = nameof(OrdineCreatoEvent),
                    Payload = JsonSerializer.Serialize(eventoCreato)
                };


                // 3. SALVA IL MESSAGGIO NELLA TABELLA OUTBOX
                var sqlOutbox = @"
                INSERT INTO Outbox (Id, OccurredOnUtc, Type, Payload)
                VALUES (@Id, @OccurredOnUtc, @Type, @Payload);";
                await connection.ExecuteAsync(sqlOutbox, outboxMessage, transaction);

                // 4. CONFERMA LA TRANSAZIONE (SALVA ORDINE E MESSAGGIO OUTBOX INSIEME)
                await transaction.CommitAsync();

                return (nuovoOrdineId, outboxMessage);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Errore durante la creazione dell'ordine e del messaggio Outbox.");
                throw;
            }
        }

        /// <summary>
        /// Aggiorna solo lo stato e le note di un ordine.
        /// Cruciale per l'orchestratore per tracciare l'avanzamento della saga.    
        /// </summary>
        /// <param name="id"></param>
        /// <param name="nuovoStato"></param>
        /// <param name="noteAggiuntive"></param>
        /// <returns></returns>
        public async Task<bool> UpdateStatoOrdineAsync(string id, short nuovoStato, string? noteAggiuntive = null)
        {
            using var connection = new SqlConnection(_connectionString);
            var sql = @"UPDATE ORDINI SET Stato = @nuovoStato, Note = ISNULL(Note, '') + @note WHERE Id = @id";

            var righeInteressate = await connection.ExecuteAsync(sql, new
            {
                id,
                nuovoStato,
                note = noteAggiuntive == null ? "" : $"\n[SAGA]: {noteAggiuntive}"
            });

            return righeInteressate > 0;
        }
    }
}
