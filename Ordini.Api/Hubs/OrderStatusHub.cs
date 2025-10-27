using Microsoft.AspNetCore.SignalR;

namespace Ordini.Api.Hubs
{
    /// <summary>
    /// Questo Hub gestisce la comunicazione in tempo reale.
    /// Ha due responsabilità:
    /// 1. Permettere ai browser di "iscriversi" a notifiche per un ordine.
    /// 2. Ricevere messaggi dal worker di notifiche e inoltrarli ai browser iscritti.
    /// </summary>
    public class OrderStatusHub : Hub
    {
        private readonly ILogger<OrderStatusHub> _logger;

        public OrderStatusHub(ILogger<OrderStatusHub> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Metodo chiamato dai BROWSER (Client Frontend).
        /// Quando un utente carica la pagina dell'ordine, il suo browser
        /// chiama questo metodo per unirsi a un "gruppo" di notifica.
        /// </summary>
        /// <param name="ordineId">L'ID dell'ordine (o SagaId) a cui iscriversi.</param>
        public async Task SubscribeToOrder(string ordineId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, ordineId);
            _logger.LogInformation("Client {ConnectionId} iscritto al gruppo {OrdineId}", Context.ConnectionId, ordineId);
        }

        /// <summary>
        /// Metodo chiamato dal WORKER (Notifiche.Processor).
        /// Il worker chiama questo metodo per inviare un aggiornamento.
        /// L'Hub lo inoltra a tutti i client (browser) iscritti a quel gruppo.
        /// </summary>
        /// <param name="ordineId">Il gruppo a cui inviare il messaggio.</param>
        /// <param name="status">Il nuovo stato (es. "COMPLETATO", "FALLITO").</param>
        /// <param name="motivo">Un messaggio descrittivo.</param>
        public async Task SendNotificationToGroup(string ordineId, string status, string motivo)
        {
            _logger.LogInformation("Invio notifica al gruppo {OrdineId}: {Status}", ordineId, status);

            await Clients.Group(ordineId)
                .SendAsync("OrderStatusUpdate", new { Status = status, Motivo = motivo });
        }
    }
}
