using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato da Inventario.Processor quando le scorte per un ordine
    /// sono state verificate e riservate con successo.
    /// </summary>
    public class InventarioRiservatoEvent
    {
        public string OrdineId { get; set; } = string.Empty;
        public string CodiceCliente { get; set; } = string.Empty;
        public decimal ImportoTotale { get; set; }

        // --- AGGIUNTA CHIAVE ---
        // Trasportiamo i dettagli dei prodotti al passo successivo (Pagamenti).
        // Il servizio Pagamenti non li userà direttamente, ma li terrà "in tasca"
        // nel caso in cui debba pubblicare un evento di fallimento.
        public List<DettaglioProdotto> Dettagli { get; set; } = new();
    }
}
