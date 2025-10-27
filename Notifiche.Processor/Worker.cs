using Microsoft.AspNetCore.SignalR.Client;
using Ordini.Contracts.Events;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;


namespace Notifiche.Processor
{
    /// <summary>
    /// Un worker service dedicato che agisce come un ponte:
    /// 1. Ascolta gli eventi finali della saga da RabbitMQ.
    /// 2. Agisce come CLIENT SignalR, connettendosi all'Hub dell'API.
    /// 3. Inoltra le notifiche all'Hub, che a sua volta le invia ai browser corretti.
    /// </summary>
    public class Worker : BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly IConnection _rabbitConnection;
        private readonly HubConnection _hubConnection; // Il client SignalR
        private IModel? _channel;

        private const string EventExchangeName = "saga.eventi.exchange";
        private const string QueueName = "notifiche.processor.queue";

        public Worker(
            ILogger<Worker> logger,
            IConnection rabbitConnection,
            HubConnection hubConnection)
        {
            _logger = logger;
            _rabbitConnection = rabbitConnection;
            _hubConnection = hubConnection;
        }

        public override async Task StartAsync(CancellationToken cancellationToken)
        {
            // 1. Configurazione RabbitMQ
            _channel = _rabbitConnection.CreateModel();
            _channel.ExchangeDeclare(EventExchangeName, ExchangeType.Topic, durable: true);
            _channel.QueueDeclare(QueueName, durable: true, exclusive: false, autoDelete: false);

            // Sottoscrive la coda a tutti gli eventi che indicano la fine di una saga
            _channel.QueueBind(QueueName, EventExchangeName, "pagamento.riuscito");
            _channel.QueueBind(QueueName, EventExchangeName, "pagamento.fallito");
            _channel.QueueBind(QueueName, EventExchangeName, "inventario.non.disponibile");

            _logger.LogInformation("Coda '{QueueName}' collegata all'exchange '{EventExchangeName}'", QueueName, EventExchangeName);

            // 2. Connessione all'Hub SignalR
            // Tenta di connettersi all'Hub (ospitato su Ordini.Api) all'avvio.
            // Il builder nel Program.cs gestisce già la riconnessione automatica.
            try
            {
                _logger.LogInformation("Tentativo di connessione all'Hub SignalR...");
                await _hubConnection.StartAsync(cancellationToken);
                _logger.LogInformation("Client SignalR connesso all'Hub.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Impossibile connettersi all'Hub SignalR all'avvio.");
            }

            await base.StartAsync(cancellationToken);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Assicura che il canale sia pronto
            if (_channel == null)
            {
                _logger.LogError("Canale RabbitMQ non inizializzato. Il worker non può avviarsi.");
                return;
            }

            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.Received += OnEventReceived;
            _channel.BasicConsume(QueueName, autoAck: true, consumer: consumer);

            // Mantiene il servizio in esecuzione
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }

        private async Task OnEventReceived(object sender, BasicDeliverEventArgs ea)
        {
            // Se non siamo connessi all'hub, non possiamo inviare notifiche.
            // Il messaggio verrà scartato (autoAck=true).
            // Con autoAck=false e una DLX, potremmo gestirlo meglio, ma per le notifiche è accettabile.
            if (_hubConnection.State != HubConnectionState.Connected)
            {
                _logger.LogWarning("Ricevuto evento RabbitMQ ma non connesso all'Hub SignalR. Messaggio ignorato.");
                return;
            }

            var routingKey = ea.RoutingKey;
            var message = Encoding.UTF8.GetString(ea.Body.ToArray());
            _logger.LogInformation("Worker di Notifiche ha ricevuto evento: [{RoutingKey}]", routingKey);

            string status = "ERRORE";
            string motivo = "Evento non riconosciuto";
            string ordineId = "";

            try
            {
                // Determina lo stato e l'ID dell'ordine in base all'evento ricevuto
                switch (routingKey)
                {
                    case "pagamento.riuscito":
                        var pagSuccess = JsonSerializer.Deserialize<PagamentoRiuscitoEvent>(message);
                        if (pagSuccess != null)
                        {
                            ordineId = pagSuccess.OrdineId;
                            status = "COMPLETATO";
                            motivo = "Il tuo ordine è stato elaborato con successo.";
                        }
                        break;

                    case "pagamento.fallito":
                        var pagFail = JsonSerializer.Deserialize<PagamentoFallitoEvent>(message);
                        if (pagFail != null)
                        {
                            ordineId = pagFail.OrdineId;
                            status = "FALLITO";
                            motivo = $"Il pagamento è fallito: {pagFail.Motivo}";
                        }
                        break;

                    case "inventario.non.disponibile":
                        var invFail = JsonSerializer.Deserialize<InventarioNonDisponibileEvent>(message);
                        if (invFail != null)
                        {
                            ordineId = invFail.OrdineId;
                            status = "ANNULLATO";
                            motivo = $"Ordine annullato: {invFail.Motivo}";
                        }
                        break;

                    default:
                        _logger.LogWarning("Routing key non gestita: {RoutingKey}", routingKey);
                        return;
                }
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Errore di deserializzazione JSON per il messaggio. RoutingKey: {RoutingKey}", routingKey);
                return;
            }


            if (ordineId != "")
            {
                try
                {
                    // Invia la notifica all'Hub (su Ordini.Api),
                    // che la inoltrerà ai client giusti.
                    await _hubConnection.InvokeAsync("SendNotificationToGroup", ordineId.ToString(), status, motivo);
                    _logger.LogInformation("Notifica per OrdineId {OrdineId} inviata all'Hub.", ordineId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Errore durante l'invio della notifica all'Hub SignalR.");
                }
            }
        }

        // Implementa IAsyncDisposable per chiudere correttamente la connessione all'Hub
        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            _channel?.Close();
            _channel?.Dispose();

            if (_hubConnection != null)
            {
                await _hubConnection.DisposeAsync();
            }

            await base.StopAsync(cancellationToken);
        }
    }
}