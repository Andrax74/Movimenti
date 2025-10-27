using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato dall'API quando un utente richiede la cancellazione di un ordine.
    /// </summary>
    public class OrdineCancellazioneRichiestaEvent
    {
        public Guid SagaId { get; set; } = Guid.NewGuid();
        public Guid OrdineId { get; set; }
    }
}
