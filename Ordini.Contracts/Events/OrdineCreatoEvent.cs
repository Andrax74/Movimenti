using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    public record DettaglioProdotto(string CodArt, int Qta, decimal Prezzo);

    /// <summary>
    /// Pubblicato da Ordini.Processor dopo che l'ordine è stato salvato
    /// con stato iniziale. Questo evento è il trigger per i servizi
    /// di Inventario e Pagamenti.
    /// </summary>
    public class OrdineCreatoEvent
    {
        public string OrdineId { get; set; } = string.Empty;
        public string CodiceCliente { get; set; } = string.Empty;
        public decimal ImportoTotale { get; set; }
        public List<DettaglioProdotto> Dettagli { get; set; } = new();
    }
}
