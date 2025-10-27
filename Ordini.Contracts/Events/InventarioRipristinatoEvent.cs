using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato da Inventario.Processor dopo aver eseguito con successo
    /// l'azione compensativa di ripristino delle scorte a seguito
    /// di un fallimento della saga (es. pagamento fallito).
    /// </summary>
    public class InventarioRipristinatoEvent
    {
        public string OrdineId { get; set; } = string.Empty;
    }
}
