using Ordini.Contracts.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Ordini.Contracts.Events
{
    /// <summary>
    /// Pubblicato dall'API quando un client invia un nuovo ordine.
    /// Dà il via all'intera saga coreografata.
    /// </summary>
    public class OrdineRichiestoEvent
    {
        public Guid SagaId { get; set; } = Guid.NewGuid();
        public Ordine Ordine { get; set; } = new();
    }
}
