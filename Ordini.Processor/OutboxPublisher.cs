using Dapper;
using Microsoft.Data.SqlClient;
using Ordini.Contracts.Events;
using Ordini.Processor.Models;
using RabbitMQ.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Processor
{
    /// <summary>
    ///  Servizio di background che periodicamente legge i messaggi dalla tabella Outbox
    /// </summary>
    public class OutboxPublisher : BackgroundService
    {
        private readonly ILogger<OutboxPublisher> _logger;
        private readonly IConfiguration _configuration;
        private readonly IConnection _rabbitConnection;
        private readonly TimeSpan _period = TimeSpan.FromSeconds(5);

        public OutboxPublisher(ILogger<OutboxPublisher> logger, IConfiguration configuration, IConnection rabbitConnection)
        {
            _logger = logger;
            _configuration = configuration;
            _rabbitConnection = rabbitConnection;
        }

        // Metodo principale del servizio di background
        // Esegue il polling della tabella Outbox a intervalli regolari
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Timer periodico per eseguire il polling
            using var timer = new PeriodicTimer(_period);

            // Continua finché non viene richiesto lo stop
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await ProcessOutboxMessagesAsync();
            }
        }

        // Metodo che legge e pubblica i messaggi dalla tabella Outbox
        // in batch di 10 alla volta
        private async Task ProcessOutboxMessagesAsync()
        {
            const string sqlSelect = "SELECT TOP (10) * FROM Outbox WHERE IsProcessed = 0 ORDER BY OccurredOnUtc";

            using var connection = new SqlConnection(_configuration.GetConnectionString("MainDbConString"));
            var messages = await connection.QueryAsync<OutboxMessage>(sqlSelect);

            if (!messages.Any())
                return;

            _logger.LogInformation("Trovati {count} messaggi nell'Outbox da pubblicare.", messages.Count());

            // Pubblica ogni messaggio su RabbitMQ
            using var channel = _rabbitConnection.CreateModel();
            channel.ExchangeDeclare("saga.eventi.exchange", ExchangeType.Topic, durable: true);

            foreach (var message in messages)
            {
                try
                {
                    var routingKey = GetRoutingKeyForType(message.Type);
                    var body = Encoding.UTF8.GetBytes(message.Payload);
                    channel.BasicPublish("saga.eventi.exchange", routingKey, null, body);

                    // Se la pubblicazione ha successo, marca il messaggio come processato
                    const string sqlUpdate = "UPDATE Outbox SET IsProcessed = 1, ProcessedOnUtc = @ProcessedOnUtc WHERE Id = @Id";
                    await connection.ExecuteAsync(sqlUpdate, new { ProcessedOnUtc = DateTime.UtcNow, message.Id });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Errore durante la pubblicazione del messaggio Outbox {Id}", message.Id);
                    // Non fare nulla, il messaggio verrà ritentato al prossimo ciclo.
                }
            }
        }


        // Mappa il tipo di evento alla routing key appropriata
        private string GetRoutingKeyForType(string type)
        {
            // Mappa il tipo di evento alla sua routing key
            return type switch
            {
                nameof(OrdineCreatoEvent) => "ordini.ordine.creato",
                // Aggiungi altri mapping qui se necessario
                _ => "eventi.sconosciuti"
            };
        }
        

    }
}
