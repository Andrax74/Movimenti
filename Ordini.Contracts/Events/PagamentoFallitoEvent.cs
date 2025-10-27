using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato da Pagamenti.Processor quando il pagamento per un ordine è fallito.
    /// Questo evento innescherà le azioni compensative (rollback).
    /// </summary>
    public class PagamentoFallitoEvent
    {
        public string OrdineId { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;

        // Aggiungiamo i dettagli dei prodotti. Questo è necessario
        // per permettere al servizio di inventario di eseguire la compensazione.
        public List<DettaglioProdotto> Dettagli { get; set; } = new();
    }
}
