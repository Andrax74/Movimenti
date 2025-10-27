using Ordini.Contracts.Events;
using Ordini.Contracts.Models;
using Pagamenti.Processor.Services;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace Pagamenti.Processor
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IConnection _rabbitConnection;
        private IModel? _channel;

        private const string EventExchangeName = "saga.eventi.exchange";
        private const string QueueName = "pagamenti.processor.queue";

        public Worker(
            ILogger<Worker> logger,
            IServiceProvider serviceProvider,
            IConnection rabbitConnection)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _rabbitConnection = rabbitConnection;
        }

        public override Task StartAsync(CancellationToken cancellationToken)
        {
            // Configura RabbitMQ
            _channel = _rabbitConnection.CreateModel();
            _channel.ExchangeDeclare(EventExchangeName, ExchangeType.Topic, durable: true);
            _channel.QueueDeclare(QueueName, durable: true, exclusive: false, autoDelete: false);

            // --- NUOVA SOTTOSCRIZIONE ---
            // Questo servizio si attiva solo quando l'inventario è stato riservato.
            _channel.QueueBind(QueueName, EventExchangeName, "inventario.scorte.riservate");

            _logger.LogInformation("Coda '{QueueName}' collegata all'exchange '{EventExchangeName}'", QueueName, EventExchangeName);
            return base.StartAsync(cancellationToken);
        }


        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var consumer = new AsyncEventingBasicConsumer(_channel);

            consumer.Received += OnEventReceived;

            // Imposta autoAck a false per gestire manualmente gli ack/nack
            _channel.BasicConsume(QueueName, autoAck: false, consumer);

            // Mantiene il servizio in esecuzione
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }

        // Gestisce gli eventi che FANNO AVANZARE o FALLIRE una saga
        private async Task OnEventReceived(object sender, BasicDeliverEventArgs ea)
        {
            var message = Encoding.UTF8.GetString(ea.Body.ToArray());
            _logger.LogInformation("Evento InventarioRiservatoEvent ricevuto.");

            try
            {
                // Deserializza l'evento in arrivo dall'inventario
                var evento = JsonSerializer.Deserialize<InventarioRiservatoEvent>(message);

                if (evento is null) 
                    throw new JsonException("Impossibile deserializzare InventarioRiservatoEvent.");

                using var scope = _serviceProvider.CreateScope();
                var pagamentoService = scope.ServiceProvider.GetRequiredService<PagamentoService>();

                // Chiama il servizio per simulare l'elaborazione del pagamento
                var (successo, motivo) = await pagamentoService.ProvaAdEseguirePagamento(evento);

                if (successo)
                {
                    var eventoSuccesso = new PagamentoRiuscitoEvent { OrdineId = evento.OrdineId };
                    PublishEvent("pagamento.riuscito", eventoSuccesso);

                    _logger.LogInformation("Pagamento riuscito per OrdineId: {OrdineId}", evento.OrdineId);
                }
                else
                {
                    // Crea l'evento di fallimento arricchito con i dettagli dei prodotti
                    // che ha ricevuto dall'evento precedente.
                    var eventoFallimento = new PagamentoFallitoEvent
                    {
                        OrdineId = evento.OrdineId,
                        Motivo = motivo,
                        Dettagli = evento.Dettagli
                    };

                    PublishEvent("pagamento.fallito", eventoFallimento);

                    _logger.LogWarning("Pagamento fallito per OrdineId: {OrdineId}. Motivo: {Motivo}", evento.OrdineId, motivo);
                }

                // Conferma l'elaborazione del messaggio
                _channel?.BasicAck(ea.DeliveryTag, false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errore durante l'elaborazione dell'evento di pagamento.");

                // Questa chiamata innesca l'inoltro alla Dead Letter Exchange.
                _channel?.BasicNack(ea.DeliveryTag, false, false);
            }
        }

        private void PublishEvent(string routingKey, object evento)
        {
            var messageBody = JsonSerializer.Serialize(evento);
            var body = Encoding.UTF8.GetBytes(messageBody);

            _channel?.BasicPublish(EventExchangeName, routingKey, null, body);
        }

        public override void Dispose()
        {
            _channel?.Close();
            _channel?.Dispose();
            base.Dispose();
        }
    }
}