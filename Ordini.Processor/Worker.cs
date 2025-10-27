using Ordini.Contracts.Events;
using Ordini.Processor.Services;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace Ordini.Processor;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly IConnection _rabbitConnection;
    private IModel? _channel;

    // Usiamo un unico exchange di tipo Topic per tutti gli eventi
    private const string EventExchangeName = "saga.eventi.exchange";
    private const string QueueName = "ordini.processor.queue";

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

        // Dichiara l'exchange degli eventi, assicurandosi che sia di tipo Topic
        _channel.ExchangeDeclare(EventExchangeName, ExchangeType.Topic, durable: true);

        // Dichiara la coda specifica per questo servizio
        _channel.QueueDeclare(QueueName, durable: true, exclusive: false, autoDelete: false);

        // --- Configura le sottoscrizioni agli eventi ---
        // Questo servizio è interessato a tre tipi di eventi:

        // 1. La richiesta iniziale dall'API
        _channel.QueueBind(QueueName, EventExchangeName, "api.ordine.richiesto");

        // 2. Gli eventi di fallimento che terminano la saga
        _channel.QueueBind(QueueName, EventExchangeName, "inventario.non.disponibile");
        _channel.QueueBind(QueueName, EventExchangeName, "pagamento.fallito");

        // 3. L'evento di successo finale
        _channel.QueueBind(QueueName, EventExchangeName, "pagamento.riuscito");

        _logger.LogInformation("Coda '{QueueName}' collegata all'exchange '{EventExchangeName}'", QueueName, EventExchangeName);

        return base.StartAsync(cancellationToken);
    }

    // Metodo principale del worker che gestisce i messaggi in arrivo
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Configura il consumer asincrono
        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.Received += OnEventReceived;

        //  Avvia il consumo dei messaggi dalla coda
        _channel.BasicConsume(QueueName, autoAck: false, consumer);

        // Mantiene il servizio in esecuzione
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

     // Gestisce gli eventi che FANNO AVANZARE o FALLIRE una saga
    private async Task OnEventReceived(object sender, BasicDeliverEventArgs ea)
    {
        var routingKey = ea.RoutingKey;
        var message = Encoding.UTF8.GetString(ea.Body.ToArray());
        
        _logger.LogInformation("Evento ricevuto con routing key: [{RoutingKey}]", routingKey);

        try
        {

            // Crea uno scope per ottenere i servizi necessari
            using var scope = _serviceProvider.CreateScope();

            // Ottiene il servizio OrdineService
            var ordineService = scope.ServiceProvider.GetRequiredService<OrdineService>();

            // Gestisce l'evento in base alla routing key
            switch (routingKey)
            {
                case "api.ordine.richiesto":
                    await HandleOrdineRichiesto(message, ordineService);
                    break;

                case "pagamento.riuscito":
                    var pagSuccess = JsonSerializer.Deserialize<PagamentoRiuscitoEvent>(message)!;

                    _logger.LogInformation("Saga completata per OrdineId: {OrdineId}", pagSuccess.OrdineId);
                    
                    await ordineService.UpdateStatoOrdineAsync(pagSuccess.OrdineId, 10, "Saga completata con successo."); // Stato 10 = COMPLETATO
                    break;

                case "inventario.non.disponibile":
                    var invFail = JsonSerializer.Deserialize<InventarioNonDisponibileEvent>(message)!;

                    _logger.LogError("Saga fallita per OrdineId: {OrdineId}. Motivo: {Motivo}", invFail.OrdineId, invFail.Motivo);
                    
                    await ordineService.UpdateStatoOrdineAsync(invFail.OrdineId, 99, invFail.Motivo); // Stato 99 = ANNULLATO
                    break;

                case "pagamento.fallito":
                    var pagFail = JsonSerializer.Deserialize<PagamentoFallitoEvent>(message)!;
                    
                    
                    _logger.LogError("Saga fallita per OrdineId: {OrdineId}. Motivo: {Motivo}", pagFail.OrdineId, pagFail.Motivo);
                    
                    await ordineService.UpdateStatoOrdineAsync(pagFail.OrdineId, 98, pagFail.Motivo); // Stato 98 = PAGAMENTO_FALLITO
                    break;
            }

            // Conferma l'elaborazione del messaggio
            _channel?.BasicAck(ea.DeliveryTag, false);


        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Errore nella gestione dell'evento {RoutingKey}", routingKey);

            // Questa chiamata innesca l'inoltro alla Dead Letter Exchange.
            _channel?.BasicNack(ea.DeliveryTag, false, false);
        }
    }

    // Gestisce l'evento iniziale di richiesta ordine dall'API
    private async Task HandleOrdineRichiesto(string message, OrdineService service)
    {
        var eventoRichiesta = JsonSerializer.Deserialize<OrdineRichiestoEvent>(message)!;

        eventoRichiesta.Ordine.Stato = 1; // Stato "IN_CORSO"

        // MODIFICA CHIAVE: Chiama il nuovo metodo transazionale.
        // L'evento viene salvato nel DB ma NON ancora pubblicato.
        var (nuovoId, outboxMessage) = await service.CreateOrderInOutboxTransactionAsync(eventoRichiesta.Ordine);

        _logger.LogInformation("Ordine {nuovoId} e messaggio Outbox {outboxId} salvati nel database.", nuovoId, outboxMessage.Id);
        // Il lavoro di questo worker è finito per questo messaggio.
    }

    // Pulisce le risorse
    public override void Dispose()
    {
        _channel?.Close();
        _channel?.Dispose();
        base.Dispose();
    }
}
