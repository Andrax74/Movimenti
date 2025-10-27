using Inventario.Processor.Services;
using Ordini.Contracts.Events;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;


namespace Inventario.Processor
{
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IConnection _rabbitConnection;
        private IModel? _channel;

        // Costanti per l'exchange e la coda
        private const string EventExchangeName = "saga.eventi.exchange";
        private const string QueueName = "inventario.processor.queue";

        // --- 1. DEFINIAMO I NOMI PER LA DLX (dead letter exchange) ---
        private const string DeadLetterExchangeName = "saga.eventi.exchange.dlx";
        private const string DeadLetterQueueName = "inventario.processor.queue.dlq";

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
            _channel = _rabbitConnection.CreateModel();

            // --- 1. Dichiarazione degli Exchange ---
            // Exchange principale per il flusso di eventi normale (di tipo Topic)
            _channel.ExchangeDeclare(EventExchangeName, ExchangeType.Topic, durable: true);

            // Exchange per i messaggi falliti (di tipo Fanout, più semplice per questo scopo)
            _channel.ExchangeDeclare(DeadLetterExchangeName, ExchangeType.Fanout, durable: true);


            // --- 2. Setup della Coda per i Messaggi Falliti (Dead Letter Queue) ---
            // Dichiara la coda che conterrà i messaggi che non è stato possibile processare.
            _channel.QueueDeclare(
                queue: DeadLetterQueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: null);

            // Collega la coda dei messaggi falliti al suo exchange.
            // Il routing key è vuoto perché l'exchange è di tipo Fanout.
            _channel.QueueBind(
                queue: DeadLetterQueueName,
                exchange: DeadLetterExchangeName,
                routingKey: "");


            // --- 3. Setup della Coda Principale con Collegamento alla DLX ---
            // Prepara gli argomenti per dire alla coda principale dove inviare i messaggi rifiutati.
            var arguments = new Dictionary<string, object>
            {
                { "x-dead-letter-exchange", DeadLetterExchangeName }
            };

            // Dichiara la coda di lavoro principale, passando l'argomento per la DLX.
            _channel.QueueDeclare(
                queue: QueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                arguments: arguments);

            // Collega la coda principale all'exchange degli eventi per ricevere i messaggi di business.
            // Esempio per Inventario.Processor:
            _channel.QueueBind(QueueName, EventExchangeName, "ordini.ordine.creato");
            _channel.QueueBind(QueueName, EventExchangeName, "pagamento.fallito");


            _logger.LogInformation("Topologia RabbitMQ (con DLX) dichiarata con successo per la coda: {QueueName}", QueueName);

            return base.StartAsync(cancellationToken);
        }

        // Metodo principale del worker che gestisce i messaggi in arrivo
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            //  Configura il consumer asincrono
            var consumer = new AsyncEventingBasicConsumer(_channel);
            //  Imposta il gestore per i messaggi ricevuti
            consumer.Received += OnEventReceived;
            //  Avvia il consumo dei messaggi dalla coda
            _channel.BasicConsume(QueueName, autoAck: false, consumer);
            // Mantiene il servizio in esecuzione
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }

        // Gestore principale per i messaggi in arrivo
        private async Task OnEventReceived(object sender, BasicDeliverEventArgs ea)
        {
            var routingKey = ea.RoutingKey;
            var message = Encoding.UTF8.GetString(ea.Body.ToArray());
            _logger.LogInformation("Evento ricevuto con routing key: [{RoutingKey}]", routingKey);

            try
            {
                using var scope = _serviceProvider.CreateScope();
                var inventarioService = scope.ServiceProvider.GetRequiredService<InventarioService>();

                switch (routingKey)
                {
                    case "ordini.ordine.creato":
                        await HandleOrdineCreato(message, inventarioService);
                        break;

                    case "pagamento.fallito":
                        await HandlePagamentoFallito(message, inventarioService);
                        break;
                }

                _channel?.BasicAck(ea.DeliveryTag, false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Errore nella gestione dell'evento {RoutingKey}", routingKey);

                // Questa chiamata innesca l'inoltro alla Dead Letter Exchange.
                _channel?.BasicNack(ea.DeliveryTag, false, requeue: false);
            }
        }

        // Gestione dell'evento OrdineCreato
        private async Task HandleOrdineCreato(string message, InventarioService service)
        {
            var evento = JsonSerializer.Deserialize<OrdineCreatoEvent>(message)!;
            _logger.LogInformation("Ricevuto OrdineCreatoEvent per OrdineId: {OrdineId}. Controllo scorte...", evento.OrdineId);

            // La logica di business è la stessa, ma ora è triggerata da un evento
            var (successo, errore) = await service.ProvaAdAggiornareScorte(evento);

            if (successo)
            {
                var eventoSuccesso = new InventarioRiservatoEvent
                {
                    OrdineId = evento.OrdineId,
                    CodiceCliente = evento.CodiceCliente,
                    ImportoTotale = evento.ImportoTotale,
                    Dettagli = evento.Dettagli // Passiamo i dettagli
                };
                PublishEvent("inventario.scorte.riservate", eventoSuccesso);
                _logger.LogInformation("Scorte riservate con successo per OrdineId: {OrdineId}", evento.OrdineId);
            }
            else
            {
                var eventoFallimento = new InventarioNonDisponibileEvent { OrdineId = evento.OrdineId, Motivo = errore! };
                PublishEvent("inventario.non.disponibile", eventoFallimento);
                _logger.LogError("Scorte non disponibili per OrdineId: {OrdineId}. Motivo: {Motivo}", evento.OrdineId, errore);
            }
        }

        // Gestione dell'evento PagamentoFallito
        private async Task HandlePagamentoFallito(string message, InventarioService service)
        {
            // L'evento che riceviamo ora è arricchito e contiene i dettagli dei prodotti
            var evento = JsonSerializer.Deserialize<PagamentoFallitoEvent>(message)!;
            _logger.LogWarning("Ricevuto PagamentoFallitoEvent per OrdineId: {OrdineId}. Avvio compensazione inventario...", evento.OrdineId);

            await service.ProvaARipristinareScorte(evento.OrdineId, evento.Dettagli);

            // Il resto del metodo rimane invariato
            var eventoCompensazione = new InventarioRipristinatoEvent { OrdineId = evento.OrdineId };
            PublishEvent("inventario.scorte.ripristinate", eventoCompensazione);
        }

        // Metodo helper per pubblicare eventi
        private void PublishEvent(string routingKey, object evento)
        {
            var messageBody = JsonSerializer.Serialize(evento);
            var body = Encoding.UTF8.GetBytes(messageBody);
            _channel?.BasicPublish(EventExchangeName, routingKey, null, body);
        }

        // Pulisce le risorse RabbitMQ alla chiusura del servizio
        public override void Dispose()
        {
            _channel?.Close();
            _channel?.Dispose();
            base.Dispose();
        }
    }
}

