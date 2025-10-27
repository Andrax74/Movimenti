using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato da Inventario.Processor quando uno o più prodotti
    /// in un ordine non sono disponibili a magazzino.
    /// Questo è un evento di fallimento che fermerà la saga.
    /// </summary>
    public class InventarioNonDisponibileEvent
    {
        public string OrdineId { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
    }
}
